using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace CROW.UI
{
    /// <summary>
    /// 타이틀 화면(라이브 슬럼 외곽 디오라마) + NEW GAME 시 1인칭 시점 기밀 파일철(Dossier) 연출 컨트롤러.
    /// </summary>
    public class TitleScreenController : MonoBehaviour
    {
        public enum ScreenState
        {
            TitleMenu = 0,
            FadingToDesk = 1,
            DossierClosed = 2,
            DossierOpening = 3,
            DossierInspect = 4,
            DossierConfirmed = 5,
            LoadingStage = 6
        }

        private static readonly (string key, string desc)[] ControlGuideRows =
        {
            ("A / D", "좌우 이동"),
            ("W / SPACE", "점프 · 벽 연속 점프"),
            ("S + A/D", "회피 대시   |   단독 S : 웅크리기 / 하강"),
            ("좌클릭", "근접 베기 · 적 탄환 반사 · 기믹 파괴"),
            ("우클릭", "일섬 (Dash Slash 조준 슬로우 & 돌진)"),
            ("SHIFT", "오버로드 — 타격·패링 충전 (100% 무소모 / 미완충 시 HP·지연)"),
            ("", "가드 관통 · 보스 2칸 피해 · 2연속 사용 후 과열 쿨다운(16초)"),
            ("E / R / ESC", "상호작용(E)   |   빠른 재시작(R)   |   일시정지(ESC)")
        };

        [Header("Scene Routing")]
        [SerializeField] private string firstStageSceneName = "00_Tutorial_Gate";
        [SerializeField] private string[] stageSceneNames = new[]
        {
            "00_Tutorial_Gate",
            "01_Slum_Early",
            "02_Slum_Late",
            "03_Factory_Lower",
            "04_Factory_Upper",
            "05_Boss_Prototype"
        };
        [SerializeField] private string[] stageDisplayNames = new[]
        {
            "PROLOGUE - 슬럼 검문소",
            "STAGE 1 - 슬럼 외곽",
            "STAGE 2 - 슬럼 후반",
            "STAGE 3 - 공장 하층",
            "STAGE 4 - 공장 상층",
            "STAGE 5 - 격납고 보스"
        };

        [Header("Title Diorama References")]
        [SerializeField] private Camera titleCamera;
        [SerializeField] private Transform turbineRotor;
        [SerializeField] private SpriteRenderer factoryBeaconGlow;
        [SerializeField] private SpriteRenderer factoryBeaconGlow2;
        [SerializeField] private Transform dustRoot;

        [Header("Title & 1st-Person Dossier Art Assets")]
        [SerializeField] private Texture2D titleLogoTexture;
        [SerializeField] private Texture2D deskTexture;
        [SerializeField] private Texture2D closedDossierTexture;
        [SerializeField] private Texture2D earlyLiftDossierTexture;
        [SerializeField] private Texture2D midOpenDossierTexture;
        [SerializeField] private Texture2D openDossierTexture;
        [SerializeField] private Texture2D frontRigidCoverTexture;
        [SerializeField] private Texture2D leftInteriorBoardTexture;
        [SerializeField] private Texture2D rightBoardTexture;
        [SerializeField] private Texture2D leftRobotHandTexture;
        [SerializeField] private Texture2D targetPhotoTexture;
        [SerializeField] private Sprite escortPhotoSprite;
        [SerializeField] private Texture2D featherTexture;
        [SerializeField] private Texture2D crosshairNormalTexture;
        [SerializeField] private Texture2D crosshairLockTexture;

        private ScreenState currentState = ScreenState.TitleMenu;
        private float stateTimer;
        private float fadeAlpha = 1f;
        private string pendingTargetScene;
        private bool showStageSelect;
        private bool showSpeedrunNotice;
        private bool showControls;
        private bool showOptions;
        private int hoveredMenuId = -1;
        private int selectedMenuIndex = 0;
        private bool wasHoveringTarget;
        private readonly Rect[] menuItemRects = new Rect[7];
        private Rect[] stageItemRects = Array.Empty<Rect>();
        private Rect resetProgressRect;
        private float resetConfirmTimer;

        // Dossier animation state
        private float dossierDropProgress;
        private float dossierOpenProgress;
        private float inspectElapsed;
        private bool stampSlammed;
        private float stampBounceTimer;
        private float deskShakeTimer;
        private float slashProgress;
        private Vector3 camBasePos;

        // Cached textures & styles
        private Texture2D whiteTex;
        private Texture2D scanlineTex;
        private AudioSource sfxSource;
        private AudioClip clipHoverTick;
        private AudioClip clipClickConfirm;
        private AudioClip clipDeskThud;
        private AudioClip clipPaperFlip;
        private AudioClip clipStampSlam;
        private AudioClip clipSlashDraw;

        private GUIStyle titleMainStyle;
        private GUIStyle titleSubStyle;
        private GUIStyle menuBtnStyle;
        private GUIStyle menuBtnHoverStyle;
        private GUIStyle panelHeaderStyle;
        private GUIStyle panelBodyStyle;
        private GUIStyle dossierHeaderStyle;
        private GUIStyle dossierBodyStyle;
        private GUIStyle dossierLeftHeaderStyle;
        private GUIStyle dossierLeftBodyStyle;
        private GUIStyle dossierLeftSubStyle;
        private GUIStyle dossierSubStyle;
        private GUIStyle escortLabelStyle;
        private GUIStyle stampStyle;
        private GUIStyle promptStyle;
        private GUIStyle titleFooterStyle;
        private int cachedStyleScaleKey = -1;

        private static readonly string[] BriefingLines = new[]
        {
            "대상 : 제4 군수공장장",
            "위치 : 최상층 격납고 (슬럼 외곽 경유)",
            "호위 : 중장갑 경비 메크 [MK-IV] + 다수 병력",
            "",
            "지령 :",
            "  경비망을 돌파하고 타겟을 사살하라.",
            "  회유 및 협상 시도는 일절 무시할 것."
        };

        public ScreenState CurrentState => currentState;

        private void Awake()
        {
            Time.timeScale = 1f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = false;

            if (titleCamera == null) titleCamera = Camera.main;
            if (titleCamera != null) camBasePos = titleCamera.transform.position;

            EnsureRuntimeTextures();
            EnsureAudio();
        }

        private void OnDisable()
        {
            Cursor.visible = true;
            Cursor.lockState = CursorLockMode.None;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;
            stateTimer += dt;

            // Title diorama subtle motion
            if (turbineRotor != null)
            {
                turbineRotor.Rotate(0f, 0f, -28f * dt);
            }
            if (factoryBeaconGlow != null)
            {
                float pulse = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2.1f));
                Color c = factoryBeaconGlow.color;
                c.a = pulse * 0.85f;
                factoryBeaconGlow.color = c;
            }
            if (factoryBeaconGlow2 != null)
            {
                float pulse2 = 0.35f + 0.65f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 2.1f + 1.4f));
                Color c2 = factoryBeaconGlow2.color;
                c2.a = pulse2 * 0.80f;
                factoryBeaconGlow2.color = c2;
            }
            if (titleCamera != null && currentState == ScreenState.TitleMenu)
            {
                Vector2 mNorm = GetNormalizedMouse();
                Vector3 sway = new Vector3((mNorm.x - 0.5f) * 0.32f, (mNorm.y - 0.5f) * 0.14f, 0f);
                titleCamera.transform.position = Vector3.Lerp(titleCamera.transform.position, camBasePos + sway, dt * 4f);
            }

            if (deskShakeTimer > 0f)
            {
                deskShakeTimer = Mathf.Max(0f, deskShakeTimer - dt);
            }

            if (stampBounceTimer > 0f)
            {
                stampBounceTimer = Mathf.Max(0f, stampBounceTimer - dt);
            }

            if (resetConfirmTimer > 0f)
            {
                resetConfirmTimer = Mathf.Max(0f, resetConfirmTimer - dt);
            }

            UpdateStateMachine(dt);
        }

        private void UpdateStateMachine(float dt)
        {
            bool spaceOrEnter = WasConfirmKeyPressed();
            bool escPressed = WasCancelKeyPressed();
            bool leftClick = WasLeftMousePressed();

            switch (currentState)
            {
                case ScreenState.TitleMenu:
                    fadeAlpha = Mathf.MoveTowards(fadeAlpha, 0f, dt * 2.2f);
                    if (escPressed)
                    {
                        if (showOptions) GameSettingsManager.Save();
                        showStageSelect = false;
                        showSpeedrunNotice = false;
                        showControls = false;
                        showOptions = false;
                    }
                    else
                    {
                        HandleTitleMenuInput(spaceOrEnter, leftClick);
                    }
                    break;

                case ScreenState.FadingToDesk:
                    fadeAlpha = Mathf.MoveTowards(fadeAlpha, 1f, dt * 3.4f);
                    if (fadeAlpha >= 0.99f)
                    {
                        SetState(ScreenState.DossierClosed);
                        PlaySfx(clipDeskThud, 0.85f);
                        deskShakeTimer = 0.14f;
                    }
                    break;

                case ScreenState.DossierClosed:
                    fadeAlpha = Mathf.MoveTowards(fadeAlpha, 0f, dt * 3.2f);
                    dossierDropProgress = Mathf.Clamp01(stateTimer / 0.32f);
                    if (escPressed)
                    {
                        ReturnToTitleMenu();
                        return;
                    }
                    if (stateTimer >= 0.25f && (spaceOrEnter || leftClick))
                    {
                        PlaySfx(clipPaperFlip, 0.95f);
                        SetState(ScreenState.DossierOpening);
                    }
                    break;

                case ScreenState.DossierOpening:
                    dossierOpenProgress = Mathf.Clamp01(stateTimer / 1.85f);
                    if (dossierOpenProgress >= 1f)
                    {
                        inspectElapsed = 0f;
                        stampSlammed = false;
                        deskShakeTimer = 0.08f;
                        PlaySfx(clipDeskThud, 0.38f);
                        SetState(ScreenState.DossierInspect);
                    }
                    break;

                case ScreenState.DossierInspect:
                    inspectElapsed += dt;
                    if (!stampSlammed && inspectElapsed >= 0.58f)
                    {
                        stampSlammed = true;
                        stampBounceTimer = 0.24f;
                        deskShakeTimer = 0.16f;
                        PlaySfx(clipStampSlam, 0.92f);
                    }
                    if (escPressed)
                    {
                        ReturnToTitleMenu();
                        return;
                    }
                    if (inspectElapsed >= 0.22f && (spaceOrEnter || leftClick))
                    {
                        PlaySfx(clipSlashDraw, 0.95f);
                        slashProgress = 0f;
                        deskShakeTimer = 0.18f;
                        SetState(ScreenState.DossierConfirmed);
                    }
                    break;

                case ScreenState.DossierConfirmed:
                    slashProgress = Mathf.Clamp01(stateTimer / 0.24f);
                    if (stateTimer >= 0.42f)
                    {
                        fadeAlpha = Mathf.MoveTowards(fadeAlpha, 1f, dt * 2.8f);
                        if (fadeAlpha >= 0.99f)
                        {
                            LoadPendingStage();
                        }
                    }
                    break;

                case ScreenState.LoadingStage:
                    fadeAlpha = Mathf.MoveTowards(fadeAlpha, 1f, dt * 3.6f);
                    if (fadeAlpha >= 0.99f)
                    {
                        LoadPendingStage();
                    }
                    break;
            }
        }

        private void HandleTitleMenuInput(bool spaceOrEnter, bool leftClick)
        {
            bool hasContinue = GameProgressManager.HasSaveData;
            int menuCount = hasContinue ? 7 : 6;
            selectedMenuIndex = Mathf.Clamp(selectedMenuIndex, 0, menuCount - 1);

            if (Keyboard.current != null && !showStageSelect && !showSpeedrunNotice && !showControls && !showOptions)
            {
                if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.sKey.wasPressedThisFrame)
                {
                    selectedMenuIndex = (selectedMenuIndex + 1) % menuCount;
                    PlaySfx(clipHoverTick, 0.45f);
                }
                else if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame)
                {
                    selectedMenuIndex = (selectedMenuIndex + menuCount - 1) % menuCount;
                    PlaySfx(clipHoverTick, 0.45f);
                }
            }

            Vector2 guiMouse = GetGuiMousePos();
            int clickedMain = -1;
            if (!showOptions)
            {
                for (int i = 0; i < menuCount; i++)
                {
                    if (menuItemRects[i].width > 0f && menuItemRects[i].Contains(guiMouse))
                    {
                        selectedMenuIndex = i;
                        if (leftClick) clickedMain = i;
                    }
                }
            }

            if (showStageSelect && leftClick)
            {
                if (resetProgressRect.width > 0f && resetProgressRect.Contains(guiMouse))
                {
                    if (resetConfirmTimer > 0f)
                    {
                        GameProgressManager.ResetAllProgress();
                        resetConfirmTimer = 0f;
                        selectedMenuIndex = 0;
                        PlaySfx(clipClickConfirm, 0.8f);
                    }
                    else
                    {
                        resetConfirmTimer = 2.6f;
                        PlaySfx(clipHoverTick, 0.65f);
                    }
                    return;
                }

                if (stageItemRects != null)
                {
                    for (int i = 0; i < stageItemRects.Length && i < stageSceneNames.Length; i++)
                    {
                        if (stageItemRects[i].width > 0f && stageItemRects[i].Contains(guiMouse))
                        {
                            if (GameProgressManager.IsStageUnlocked(stageSceneNames[i]))
                            {
                                JumpToStage(stageSceneNames[i]);
                            }
                            else
                            {
                                PlaySfx(clipHoverTick, 0.35f);
                            }
                            return;
                        }
                    }
                }
            }

            int activated = clickedMain;
            if (activated < 0 && spaceOrEnter && !showStageSelect && !showSpeedrunNotice && !showControls && !showOptions)
            {
                activated = selectedMenuIndex;
            }
            if (activated < 0 && showSpeedrunNotice && spaceOrEnter)
            {
                showSpeedrunNotice = false;
                PlaySfx(clipHoverTick, 0.55f);
                return;
            }
            if (activated < 0) return;

            int logicalAction = hasContinue ? activated : activated + 1;
            switch (logicalAction)
            {
                case 0:
                    showStageSelect = false;
                    showSpeedrunNotice = false;
                    showControls = false;
                    showOptions = false;
                    JumpToStage(GameProgressManager.ContinueScene);
                    break;
                case 1:
                    BeginNewGameBriefing();
                    break;
                case 2:
                    PlaySfx(clipClickConfirm, GameProgressManager.IsSpeedrunUnlocked ? 0.78f : 0.45f);
                    showSpeedrunNotice = !showSpeedrunNotice;
                    showStageSelect = false;
                    showControls = false;
                    showOptions = false;
                    break;
                case 3:
                    PlaySfx(clipClickConfirm, 0.7f);
                    showStageSelect = !showStageSelect;
                    showSpeedrunNotice = false;
                    resetConfirmTimer = 0f;
                    showControls = false;
                    showOptions = false;
                    break;
                case 4:
                    PlaySfx(clipClickConfirm, 0.7f);
                    showControls = !showControls;
                    showStageSelect = false;
                    showSpeedrunNotice = false;
                    showOptions = false;
                    break;
                case 5:
                    PlaySfx(clipClickConfirm, 0.7f);
                    showOptions = !showOptions;
                    showStageSelect = false;
                    showSpeedrunNotice = false;
                    showControls = false;
                    break;
                case 6:
                    PlaySfx(clipClickConfirm, 0.7f);
                    QuitGame();
                    break;
            }
        }

        private void SetState(ScreenState next)
        {
            currentState = next;
            stateTimer = 0f;
            if (next == ScreenState.DossierClosed) dossierDropProgress = 0f;
            if (next == ScreenState.DossierOpening) dossierOpenProgress = 0f;
        }

        public void BeginNewGameBriefing()
        {
            if (currentState != ScreenState.TitleMenu) return;
            pendingTargetScene = firstStageSceneName;
            showStageSelect = false;
            showSpeedrunNotice = false;
            showControls = false;
            showOptions = false;
            PlaySfx(clipClickConfirm, 0.8f);
            SetState(ScreenState.FadingToDesk);
        }

        public void JumpToStage(string sceneName)
        {
            if (string.IsNullOrEmpty(sceneName)) return;
            pendingTargetScene = sceneName;
            PlaySfx(clipClickConfirm, 0.85f);
            SetState(ScreenState.LoadingStage);
        }

        private void ReturnToTitleMenu()
        {
            PlaySfx(clipHoverTick, 0.7f);
            fadeAlpha = 0.65f;
            SetState(ScreenState.TitleMenu);
        }

        private void LoadPendingStage()
        {
            if (currentState == ScreenState.DossierConfirmed)
            {
                GameProgressManager.ResetCurrentRunStats();
            }
            string target = string.IsNullOrEmpty(pendingTargetScene) ? firstStageSceneName : pendingTargetScene;
            Cursor.visible = true;
            CROW.Player.PlayerSkill_Overload.ClearSceneCarryOver();
            if (KatanaGameLoopUI.Instance != null)
            {
                KatanaGameLoopUI.Instance.TransitionToScene(target);
            }
            else
            {
                SceneManager.LoadScene(target);
            }
        }

        private void OnGUI()
        {
            if (!showOptions && Event.current.type != EventType.Repaint) return;
            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);
            EnsureStyles(uiScale);

            if (currentState == ScreenState.TitleMenu || currentState == ScreenState.FadingToDesk || currentState == ScreenState.LoadingStage)
            {
                DrawTitleMenuUI(sw, sh, uiScale);
            }
            else
            {
                DrawFirstPersonDossierUI(sw, sh, uiScale);
            }

            if (fadeAlpha > 0.005f)
            {
                Color prev = GUI.color;
                GUI.color = new Color(0.02f, 0.02f, 0.03f, fadeAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);
                GUI.color = prev;
            }

            DrawCrosshairCursor(uiScale);
        }

        private void DrawTitleMenuUI(float sw, float sh, float s)
        {
            Color prev = GUI.color;

            // Subtle Katana Zero VHS/CRT scanline pass across screen
            if (GameSettingsManager.ScanlinesEnabled && scanlineTex != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.22f);
                GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, sh), scanlineTex, new Rect(0f, 0f, 1f, sh / 4f));
                GUI.color = prev;
            }

            // Soft top vignette for neon sign contrast (zero boxy sidebar!)
            GUI.color = new Color(0.02f, 0.02f, 0.05f, 0.32f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh * 0.42f), whiteTex);
            GUI.color = prev;

            // Giant Neon Chrome CROW Logo floating in the dark night sky
            float logoW = Mathf.Min(sw * 0.44f, 720f * s);
            float logoH = titleLogoTexture != null
                ? logoW * ((float)titleLogoTexture.height / Mathf.Max(1, titleLogoTexture.width))
                : 168f * s;
            float logoX = 76f * s;
            float logoY = 48f * s;

            if (titleLogoTexture != null)
            {
                float neonPulse = 0.92f + 0.08f * Mathf.Sin(Time.unscaledTime * 3.4f);
                GUI.color = new Color(1f, 1f, 1f, neonPulse);
                GUI.DrawTexture(new Rect(logoX, logoY, logoW, logoH), titleLogoTexture, ScaleMode.ScaleToFit);
                GUI.color = prev;
            }
            else
            {
                GUI.Label(new Rect(logoX, logoY, 600f * s, 110f * s), "CROW", titleMainStyle);
            }

            float subY = logoY + logoH - 4f * s;
            GUI.Label(new Rect(logoX + 18f * s, subY, 600f * s, 28f * s),
                "CYBERNETIC NOIR ACTION  //  SLUM TO HANGAR", titleSubStyle);

            // Clean glowing neon menu rows directly over night skyline
            bool hasContinue = GameProgressManager.HasSaveData;
            int menuCount = hasContinue ? 7 : 6;
            for (int i = 0; i < menuItemRects.Length; i++) menuItemRects[i] = Rect.zero;
            resetProgressRect = Rect.zero;

            float btnX = logoX + 16f * s;
            float btnY = subY + (hasContinue ? 36f : 50f) * s;
            float btnW = 380f * s;
            float btnH = (hasContinue ? 39f : 43f) * s;
            float gap = (hasContinue ? 6f : 8f) * s;

            int newHover = -1;
            Vector2 guiMouse = GetGuiMousePos();

            void DrawNeonItem(int id, string label, float yOffset, string subBadge = null, Color? badgeColor = null)
            {
                Rect r = new Rect(btnX, btnY + yOffset, btnW, btnH);
                menuItemRects[id] = r;
                bool mouseHover = currentState == ScreenState.TitleMenu && !showOptions && r.Contains(guiMouse);
                if (mouseHover)
                {
                    newHover = id;
                }
                bool active = mouseHover || (!showStageSelect && !showSpeedrunNotice && !showControls && !showOptions && selectedMenuIndex == id);

                if (active)
                {
                    // Neon magenta-to-cyan katana slice aura behind active item
                    GUI.color = new Color(0.95f, 0.14f, 0.46f, 0.22f);
                    GUI.DrawTexture(new Rect(r.x - 8f * s, r.y + 4f * s, r.width, r.height - 8f * s), whiteTex);
                    GUI.color = new Color(0.18f, 0.96f, 1.0f, 0.95f);
                    GUI.DrawTexture(new Rect(r.x - 8f * s, r.y + r.height - 5f * s, r.width * 0.72f, 2f), whiteTex);
                    GUI.color = prev;
                }

                string displayText = active ? $"▶  {label}" : $"    {label}";
                GUI.Label(r, displayText, active ? menuBtnHoverStyle : menuBtnStyle);

                if (!string.IsNullOrEmpty(subBadge))
                {
                    Color prevCol = panelBodyStyle.normal.textColor;
                    TextAnchor prevAlign = panelBodyStyle.alignment;
                    panelBodyStyle.alignment = TextAnchor.MiddleRight;
                    panelBodyStyle.normal.textColor = badgeColor ?? new Color(0.28f, 0.96f, 1.00f, 0.92f);
                    GUI.Label(new Rect(r.x + 160f * s, r.y, r.width - 172f * s, r.height), subBadge, panelBodyStyle);
                    panelBodyStyle.normal.textColor = prevCol;
                    panelBodyStyle.alignment = prevAlign;
                }
            }

            int row = 0;
            if (hasContinue)
            {
                int contIdx = GameProgressManager.IndexOfScene(GameProgressManager.ContinueScene);
                string contTag = contIdx == 0 ? "[ PROLOGUE ]" : $"[ STAGE {contIdx} ]";
                DrawNeonItem(row++, "CONTINUE", (btnH + gap) * row - (btnH + gap), contTag);
            }
            DrawNeonItem(row, "NEW GAME", (btnH + gap) * row++);
            bool speedrunUnlocked = GameProgressManager.IsSpeedrunUnlocked;
            DrawNeonItem(
                row,
                "SPEEDRUN",
                (btnH + gap) * row++,
                speedrunUnlocked ? "[ UNLOCKED ]" : "[ LOCKED ]",
                speedrunUnlocked ? new Color(1.0f, 0.86f, 0.32f, 0.98f) : new Color(0.55f, 0.52f, 0.58f, 0.80f));
            DrawNeonItem(row, showStageSelect ? "STAGE SELECT  ▲" : "STAGE SELECT  ▼", (btnH + gap) * row++);
            DrawNeonItem(row, showControls ? "CONTROLS  ▲" : "CONTROLS  ▼", (btnH + gap) * row++);
            DrawNeonItem(row, showOptions ? "OPTIONS  ▲" : "OPTIONS  ▼", (btnH + gap) * row++);
            DrawNeonItem(row, "EXIT", (btnH + gap) * row++);

            // Compact floating modal card when Stage Select / Controls / Options open
            if (showStageSelect)
            {
                float px = btnX + btnW + 32f * s;
                float pw = Mathf.Min(560f * s, sw - px - 24f * s);
                float rowH = 40f * s;
                float resetBtnH = 30f * s;
                float ph = 88f * s + stageSceneNames.Length * (rowH + 6f * s);
                float py = Mathf.Clamp(btnY, 32f * s, Mathf.Max(32f * s, sh - ph - 52f * s));
                Rect modalRect = new Rect(px, py, pw, ph);
                CrowHudFontsAndArt.DrawSoftGlow(modalRect, new Color(0.95f, 0.18f, 0.50f, 0.18f), 7f * s);
                CrowHudFontsAndArt.DrawTacticalBevelPlate(
                    modalRect,
                    Mathf.Round(10f * s),
                    new Color(0.030f, 0.042f, 0.080f, 0.94f),
                    new Color(0.24f, 0.40f, 0.60f, 0.88f),
                    new Color(0.96f, 0.18f, 0.48f, 0.96f),
                    flushTopEdge: false);

                CrowHudFontsAndArt.DrawShadowedText(
                    new Rect(px + 16f * s, py + 8f * s, 180f * s, 28f * s),
                    "SELECT SECTOR", panelHeaderStyle, new Color(0.32f, 0.96f, 1.0f, 1f));

                int clearedCount = GameProgressManager.GetClearedCount();
                string progressTag = GameProgressManager.CampaignCompleted
                    ? $"CAMPAIGN COMPLETE  ({clearedCount}/{GameProgressManager.StageCount})"
                    : $"PROGRESS  {clearedCount} / {GameProgressManager.StageCount} CLEARED";
                Color prevBodyCol = panelBodyStyle.normal.textColor;
                TextAnchor prevBodyAlign = panelBodyStyle.alignment;
                panelBodyStyle.alignment = TextAnchor.MiddleRight;
                panelBodyStyle.normal.textColor = GameProgressManager.CampaignCompleted
                    ? new Color(0.32f, 1.00f, 0.65f, 0.96f)
                    : new Color(0.28f, 0.92f, 1.00f, 0.90f);
                GUI.Label(new Rect(px + 188f * s, py + 8f * s, Mathf.Max(120f * s, pw - 202f * s), 28f * s), progressTag, panelBodyStyle);

                if (stageItemRects == null || stageItemRects.Length != stageSceneNames.Length)
                {
                    stageItemRects = new Rect[stageSceneNames.Length];
                }
                for (int i = 0; i < stageSceneNames.Length; i++)
                {
                    string sceneName = stageSceneNames[i];
                    bool unlocked = GameProgressManager.IsStageUnlocked(sceneName);
                    int campIdx = GameProgressManager.IndexOfScene(sceneName);
                    bool cleared = campIdx >= 0 && GameProgressManager.IsStageCleared(campIdx);
                    float bestSec = campIdx >= 0 ? GameProgressManager.GetBestTimeSeconds(campIdx) : -1f;

                    Rect sr = new Rect(px + 12f * s, py + 42f * s + i * (rowH + 6f * s), pw - 24f * s, rowH);
                    stageItemRects[i] = sr;
                    bool sHover = unlocked && sr.Contains(guiMouse);
                    if (sHover) newHover = 10 + i;

                    if (!unlocked)
                    {
                        GUI.color = new Color(0.05f, 0.055f, 0.08f, 0.62f);
                    }
                    else
                    {
                        GUI.color = sHover ? new Color(0.12f, 0.42f, 0.50f, 0.88f) : new Color(0.07f, 0.09f, 0.14f, 0.80f);
                    }
                    GUI.DrawTexture(sr, whiteTex);
                    GUI.color = prev;

                    string label = i < stageDisplayNames.Length ? stageDisplayNames[i] : sceneName;
                    panelBodyStyle.alignment = TextAnchor.MiddleLeft;
                    panelBodyStyle.normal.textColor = unlocked
                        ? new Color(0.92f, 0.96f, 1.00f, 1f)
                        : new Color(0.45f, 0.48f, 0.55f, 0.72f);
                    GUI.Label(new Rect(sr.x + 12f * s, sr.y, sr.width - 170f * s, sr.height), label, panelBodyStyle);

                    panelBodyStyle.alignment = TextAnchor.MiddleRight;
                    if (!unlocked)
                    {
                        panelBodyStyle.normal.textColor = new Color(0.50f, 0.42f, 0.48f, 0.78f);
                        GUI.Label(new Rect(sr.x + sr.width - 160f * s, sr.y, 148f * s, sr.height), "LOCKED", panelBodyStyle);
                    }
                    else if (cleared)
                    {
                        panelBodyStyle.normal.textColor = new Color(0.34f, 1.00f, 0.66f, 0.98f);
                        GUI.Label(new Rect(sr.x + sr.width - 180f * s, sr.y, 168f * s, sr.height), $"CLEAR  {GameProgressManager.FormatTime(bestSec)}", panelBodyStyle);
                    }
                    else
                    {
                        panelBodyStyle.normal.textColor = new Color(0.32f, 0.94f, 1.00f, 0.92f);
                        GUI.Label(new Rect(sr.x + sr.width - 160f * s, sr.y, 148f * s, sr.height), "OPEN", panelBodyStyle);
                    }
                }

                // Progress reset button at bottom right of Select Sector modal
                float resetW = resetConfirmTimer > 0f ? 250f * s : 168f * s;
                resetProgressRect = new Rect(px + pw - resetW - 12f * s, py + ph - resetBtnH - 8f * s, resetW, resetBtnH);
                bool resetHover = resetProgressRect.Contains(guiMouse);
                GUI.color = resetConfirmTimer > 0f
                    ? new Color(0.65f, 0.12f, 0.18f, 0.90f)
                    : (resetHover ? new Color(0.24f, 0.10f, 0.14f, 0.88f) : new Color(0.10f, 0.11f, 0.16f, 0.85f));
                GUI.DrawTexture(resetProgressRect, whiteTex);
                GUI.color = prev;
                panelBodyStyle.alignment = TextAnchor.MiddleCenter;
                panelBodyStyle.normal.textColor = resetConfirmTimer > 0f
                    ? new Color(1.00f, 0.82f, 0.82f, 1f)
                    : new Color(0.72f, 0.76f, 0.84f, 0.88f);
                GUI.Label(resetProgressRect, resetConfirmTimer > 0f ? "CONFIRM RESET?" : "RESET PROGRESS", panelBodyStyle);

                panelBodyStyle.normal.textColor = prevBodyCol;
                panelBodyStyle.alignment = prevBodyAlign;
            }
            else if (showSpeedrunNotice)
            {
                float px = btnX + btnW + 32f * s;
                float pw = Mathf.Min(500f * s, sw - px - 24f * s);
                float ph = 192f * s;
                float py = Mathf.Clamp(btnY + 24f * s, 32f * s, Mathf.Max(32f * s, sh - ph - 52f * s));
                Color accent = GameProgressManager.IsSpeedrunUnlocked
                    ? new Color(1.0f, 0.84f, 0.30f, 0.96f)
                    : new Color(0.96f, 0.18f, 0.48f, 0.94f);
                Rect speedRect = new Rect(px, py, pw, ph);
                CrowHudFontsAndArt.DrawSoftGlow(speedRect, new Color(accent.r, accent.g, accent.b, 0.20f), 7f * s);
                CrowHudFontsAndArt.DrawTacticalBevelPlate(
                    speedRect,
                    Mathf.Round(10f * s),
                    new Color(0.030f, 0.042f, 0.080f, 0.94f),
                    new Color(0.24f, 0.40f, 0.60f, 0.88f),
                    accent,
                    flushTopEdge: false);

                CrowHudFontsAndArt.DrawShadowedText(
                    new Rect(px + 18f * s, py + 12f * s, pw - 36f * s, 28f * s),
                    GameProgressManager.IsSpeedrunUnlocked ? "SPEEDRUN MODE  //  UNLOCKED" : "SPEEDRUN MODE  //  LOCKED",
                    panelHeaderStyle, accent);

                Color prevCol = panelBodyStyle.normal.textColor;
                panelBodyStyle.normal.textColor = new Color(0.94f, 0.96f, 1.0f, 0.96f);
                string noticeText = GameProgressManager.IsSpeedrunUnlocked
                    ? "현재 개발 중입니다. (IN DEVELOPMENT)\n\n" +
                      "전체 캠페인 타임어택 · 구간 랩타임 비교 기능은\n추후 업데이트에서 제공될 예정입니다."
                    : "현재 개발 중입니다. (IN DEVELOPMENT)\n\n" +
                      "캠페인(STAGE 5 격납고 보스)을 클리어하면 해금됩니다.\n정식 스피드런 기능은 추후 업데이트될 예정입니다.";
                GUI.Label(new Rect(px + 16f * s, py + 48f * s, pw - 32f * s, 96f * s), noticeText, panelBodyStyle);
                panelBodyStyle.normal.textColor = new Color(0.58f, 0.72f, 0.82f, 0.85f);
                GUI.Label(new Rect(px + 16f * s, py + ph - 34f * s, pw - 32f * s, 24f * s),
                    "[ ESC / ENTER / SPEEDRUN 다시 클릭 ]  닫기", panelBodyStyle);
                panelBodyStyle.normal.textColor = prevCol;
            }
            else if (showControls)
            {
                float px = btnX + btnW + 32f * s;
                float pw = Mathf.Min(700f * s, sw - px - 24f * s);
                float ph = 292f * s;
                float py = Mathf.Clamp(btnY, 32f * s, Mathf.Max(32f * s, sh - ph - 52f * s));
                Rect cardRect = new Rect(px, py, pw, ph);
                CrowHudFontsAndArt.DrawSoftGlow(cardRect, new Color(0.16f, 0.90f, 1.0f, 0.16f), 6f * s);
                CrowHudFontsAndArt.DrawTacticalBevelPlate(
                    cardRect,
                    Mathf.Round(10f * s),
                    new Color(0.030f, 0.042f, 0.080f, 0.94f),
                    new Color(0.24f, 0.42f, 0.62f, 0.88f),
                    new Color(0.18f, 0.96f, 1.00f, 0.96f),
                    flushTopEdge: false);

                CrowHudFontsAndArt.DrawShadowedText(
                    new Rect(px + 18f * s, py + 12f * s, pw - 36f * s, 26f * s),
                    "CONTROLS  //  작전 조작 가이드", panelHeaderStyle, new Color(0.32f, 0.96f, 1.0f, 1f));

                GUI.color = new Color(0.20f, 0.88f, 1.0f, 0.30f);
                GUI.DrawTexture(new Rect(px + 18f * s, py + 42f * s, pw - 36f * s, 1.5f), whiteTex);
                GUI.color = prev;

                float rowY = py + 52f * s;
                float rowH = 28f * s;
                float keyW = 130f * s;
                float descX = px + 18f * s + keyW + 8f * s;
                float descW = px + pw - 18f * s - descX;

                for (int i = 0; i < ControlGuideRows.Length; i++)
                {
                    var entry = ControlGuideRows[i];
                    if (!string.IsNullOrEmpty(entry.key))
                    {
                        CrowHudFontsAndArt.DrawShadowedText(
                            new Rect(px + 18f * s, rowY, keyW, rowH),
                            entry.key, panelBodyStyle, new Color(0.34f, 0.96f, 1.00f, 1f));
                    }
                    bool isSubLine = string.IsNullOrEmpty(entry.key);
                    CrowHudFontsAndArt.DrawShadowedText(
                        new Rect(descX, rowY, descW, rowH),
                        entry.desc, panelBodyStyle,
                        isSubLine ? new Color(1.00f, 0.80f, 0.42f, 0.96f) : new Color(0.90f, 0.94f, 0.98f, 1f));
                    rowY += rowH;
                }
            }
            else if (showOptions)
            {
                float maxOptW = Mathf.Max(320f, sw - 40f * s);
                float pw = Mathf.Clamp(sw * 0.58f, Mathf.Min(420f * s, maxOptW), Mathf.Min(680f * s, maxOptW));
                float ph = Mathf.Min(460f * s, sh - 76f * s);
                float px = Mathf.Clamp(btnX + btnW + 28f * s, 20f * s, Mathf.Max(20f * s, sw - pw - 24f * s));
                float py = Mathf.Clamp(btnY - 40f * s, 28f * s, Mathf.Max(28f * s, sh - ph - 52f * s));
                Rect optRect = new Rect(px, py, pw, ph);
                bool closeRequested = GameSettingsManager.DrawOptionsPanel(
                    optRect, s,
                    () => PlaySfx(clipHoverTick, 0.45f),
                    () => PlaySfx(clipClickConfirm, 0.72f));
                if (closeRequested)
                {
                    showOptions = false;
                }
            }

            if (newHover != -1 && newHover != hoveredMenuId)
            {
                PlaySfx(clipHoverTick, 0.45f);
            }
            hoveredMenuId = newHover;

            GUI.Label(new Rect(btnX, sh - 42f * s, Mathf.Min(760f * s, sw - btnX - 24f * s), 28f * s),
                "[ ↑↓ / MOUSE ]  SELECT     |     [ ENTER / CLICK ]  EXECUTE", titleFooterStyle);
        }

        private void DrawFirstPersonDossierUI(float sw, float sh, float s)
        {
            Color prev = GUI.color;
            Vector2 shakeOff = Vector2.zero;
            if (deskShakeTimer > 0f)
            {
                float mag = deskShakeTimer * 48f * s;
                shakeOff = UnityEngine.Random.insideUnitCircle * mag;
            }

            // 1. 1st-Person POV Desk Background
            Rect fullRect = new Rect(shakeOff.x, shakeOff.y, sw, sh);
            if (deskTexture != null)
            {
                DrawTextureAspectFill(fullRect, deskTexture);
            }
            else
            {
                GUI.color = new Color(0.07f, 0.07f, 0.09f, 1f);
                GUI.DrawTexture(fullRect, whiteTex);
                GUI.color = prev;
            }

            // Subtle cyan visor edge vignette (1st-person cybernetic POV)
            GUI.color = new Color(0.05f, 0.85f, 1f, 0.16f);
            GUI.DrawTexture(new Rect(18f * s, 18f * s, 54f * s, 2f), whiteTex);
            GUI.DrawTexture(new Rect(18f * s, 18f * s, 2f, 54f * s), whiteTex);
            GUI.DrawTexture(new Rect(sw - 72f * s, 18f * s, 54f * s, 2f), whiteTex);
            GUI.DrawTexture(new Rect(sw - 20f * s, 18f * s, 2f, 54f * s), whiteTex);
            GUI.color = prev;

            Vector2 guiMouse = GetGuiMousePos();
            bool hoveringTargetPhoto = false;

            if (currentState == ScreenState.DossierClosed)
            {
                float ease = 1f - Mathf.Pow(1f - dossierDropProgress, 3f);
                float slideY = Mathf.Lerp(sh * 0.36f, 0f, ease);
                float closedH = sh * 0.90f;
                float closedRatio = closedDossierTexture != null
                    ? (float)closedDossierTexture.width / Mathf.Max(1, closedDossierTexture.height)
                    : 0.70f;
                float closedW = closedH * closedRatio;
                Rect closedRect = new Rect((sw - closedW) * 0.5f + shakeOff.x, (sh - closedH * 0.97f) + slideY + shakeOff.y, closedW, closedH);

                if (closedDossierTexture != null)
                {
                    GUI.DrawTexture(closedRect, closedDossierTexture, ScaleMode.StretchToFill);
                }

                DrawBottomPromptBar(sw, sh, s, "[ 좌클릭 / SPACE ]  타겟 파일철 열기     |     [ ESC ]  뒤로");
            }
            else if (currentState == ScreenState.DossierOpening)
            {
                // 딱딱한 하드커버 표지가 척추(중앙 x=50%) 경첩을 축으로 0° -> 90° -> 180° 일자로 젖혀지는 연속 연출
                float p = dossierOpenProgress;
                float closedH = sh * 0.90f;
                float closedRatio = closedDossierTexture != null
                    ? (float)closedDossierTexture.width / Mathf.Max(1, closedDossierTexture.height)
                    : 0.70f;
                float closedW = closedH * closedRatio;

                float openW = Mathf.Min(sw * 0.96f, sh * 1.72f);
                float openH = openW * (9f / 16f);
                float openBaseY = sh - openH * 0.96f;
                Rect openRect = new Rect((sw - openW) * 0.5f + shakeOff.x, openBaseY + shakeOff.y, openW, openH);
                float halfW = openRect.width * 0.50f;
                float spineX = openRect.x + halfW;

                if (p < 0.22f)
                {
                    // Stage 1 (0.00 -> 0.22): 닫힌 파일철을 중앙 척추 오른쪽 자리로 똑바로 정렬
                    float u = p / 0.22f;
                    float smoothU = u * u * (3f - 2f * u);
                    float startX = (sw - closedW) * 0.5f;
                    float targetX = spineX - closedW * 0.14f;
                    float liftY = Mathf.Sin(smoothU * Mathf.PI * 0.5f) * 12f * s;
                    float scaleBoost = Mathf.Lerp(1.0f, 1.02f, smoothU);
                    float cW = closedW * scaleBoost;
                    float cH = closedH * scaleBoost;
                    Rect closedR = new Rect(Mathf.Lerp(startX, targetX, smoothU) + shakeOff.x, (sh - cH * 0.97f) - liftY + shakeOff.y, cW, cH);

                    if (closedDossierTexture != null)
                    {
                        Matrix4x4 oldClosedMat = GUI.matrix;
                        GUIUtility.RotateAroundPivot(Mathf.Lerp(0f, 9.5f, smoothU), closedR.center);
                        GUI.DrawTexture(closedR, closedDossierTexture, ScaleMode.StretchToFill);
                        GUI.matrix = oldClosedMat;
                    }
                }
                else if (p < 0.86f)
                {
                    // Stage 2 (0.22 -> 0.86): 구부러짐 없는 딱딱한 하드커버 경첩 회전 (0° -> 180°)
                    float openT = Mathf.Clamp01((p - 0.22f) / 0.64f);
                    float easedT = openT * openT * (3f - 2f * openT);
                    float angleRad = easedT * Mathf.PI;
                    float cosA = Mathf.Cos(angleRad); // +1 -> 0 -> -1
                    float sinA = Mathf.Sin(angleRad); //  0 -> +1 -> 0

                    // 1) 바닥에 고정된 오른쪽 내지(크림 종이 + 클립 + 오른손) + 타겟 감시 사진
                    Rect rightRect = new Rect(spineX, openRect.y, halfW, openRect.height);
                    if (rightBoardTexture != null)
                    {
                        GUI.DrawTexture(rightRect, rightBoardTexture, ScaleMode.StretchToFill);
                    }
                    else if (openDossierTexture != null)
                    {
                        GUI.DrawTextureWithTexCoords(rightRect, openDossierTexture, new Rect(0.5f, 0f, 0.5f, 1f));
                    }

                    if (targetPhotoTexture != null)
                    {
                        Rect rp = new Rect(
                            openRect.x + openRect.width * 0.535f,
                            openRect.y + openRect.height * 0.115f,
                            openRect.width * 0.255f,
                            openRect.height * 0.68f);
                        float pw = rp.width * 0.76f;
                        float ph = pw * 1.15f;
                        Rect pr = new Rect(rp.x + (rp.width - pw) * 0.5f, rp.y + 8f * s, pw, ph);
                        GUI.color = new Color(0f, 0f, 0f, 0.34f);
                        GUI.DrawTexture(new Rect(pr.x + 6f * s, pr.y + 7f * s, pr.width, pr.height), whiteTex);
                        GUI.color = prev;
                        GUI.DrawTexture(pr, targetPhotoTexture, ScaleMode.StretchToFill);
                    }

                    // 2) 경첩 회전하는 딱딱한 직선 표지 판넬
                    float liftY = sinA * 10f * s;
                    float boardTop = openRect.y - liftY;
                    float boardH = openRect.height * (1f + sinA * 0.025f);
                    float boardTopInner = boardTop + boardH * 0.0625f;
                    float boardInnerH = boardH * 0.878f;

                    if (cosA >= 0f)
                    {
                        float curW = Mathf.Max(6f * s, halfW * cosA);
                        float boardRightX = spineX + curW * 0.7645f;

                        // 오른쪽 속지/사진 위로 떨어지는 표지 그림자 (표지가 들릴수록 길어지다 90°에서 수축)
                        float shadowW = sinA * 44f * s;
                        GUI.color = new Color(0f, 0f, 0f, 0.36f * (1f - easedT * 0.3f));
                        GUI.DrawTexture(new Rect(boardRightX, boardTopInner, shadowW, boardInnerH), whiteTex);
                        GUI.color = prev;

                        if (frontRigidCoverTexture != null)
                        {
                            GUI.DrawTexture(new Rect(spineX, boardTop, curW, boardH), frontRigidCoverTexture, ScaleMode.StretchToFill);
                        }

                        // 딱딱한 하드커버 판재의 두께감 (90°에 가까워질수록 두꺼운 단면 테두리 노출)
                        float edgeW = Mathf.Lerp(2f, 8f, sinA) * s;
                        GUI.color = new Color(0.54f, 0.45f, 0.32f, 0.96f);
                        GUI.DrawTexture(new Rect(boardRightX - edgeW * 0.5f, boardTopInner, edgeW, boardInnerH), whiteTex);
                        GUI.color = prev;
                    }
                    else
                    {
                        float negCos = -cosA;
                        float curW = Mathf.Max(6f * s, halfW * negCos);
                        float boardLeftX = spineX - curW * 0.763f;

                        // 책상 위에 드리워지는 그림자
                        float shadowPad = sinA * 26f * s;
                        GUI.color = new Color(0f, 0f, 0f, 0.42f * sinA);
                        GUI.DrawTexture(new Rect(boardLeftX - shadowPad, boardTopInner + 6f * s, curW * 0.76f + shadowPad, boardInnerH), whiteTex);
                        GUI.color = prev;

                        if (leftInteriorBoardTexture != null)
                        {
                            GUI.DrawTexture(new Rect(spineX - curW, boardTop, curW, boardH), leftInteriorBoardTexture, ScaleMode.StretchToFill);
                        }
                        else if (openDossierTexture != null)
                        {
                            GUI.DrawTextureWithTexCoords(new Rect(spineX - curW, boardTop, curW, boardH), openDossierTexture, new Rect(0f, 0f, 0.5f, 1f));
                        }

                        // 90° -> 180°로 내려앉는 하드커버 바깥쪽 두께 단면
                        float edgeW = Mathf.Lerp(0f, 8f, sinA) * s;
                        if (edgeW > 0.6f)
                        {
                            GUI.color = new Color(0.24f, 0.24f, 0.25f, 0.96f);
                            GUI.DrawTexture(new Rect(boardLeftX - edgeW * 0.5f, boardTopInner, edgeW, boardInnerH), whiteTex);
                            GUI.color = prev;
                        }
                    }

                    // 3) 왜곡(찌그러짐) 없이 1:1 비율 그대로 표지 끝단을 잡고 넘기는 맨 기계 왼손
                    if (leftRobotHandTexture != null)
                    {
                        float handCenterX = spineX + cosA * halfW * 0.66f;
                        float handLiftY = sinA * 6f * s;
                        Rect handRect = new Rect(handCenterX - halfW * 0.34f, openRect.y - handLiftY, halfW, openRect.height + handLiftY);
                        GUI.DrawTexture(handRect, leftRobotHandTexture, ScaleMode.StretchToFill);
                    }
                }
                else
                {
                    // Stage 3 (0.86 -> 1.00): 양쪽 기계 손으로 딱딱한 서류철을 책상 위에 내려놓는 정착 바운스
                    float settleU = (p - 0.86f) / 0.14f;
                    float dampedBounce = Mathf.Sin(settleU * Mathf.PI) * (1f - settleU * 0.45f) * 7f * s;
                    Rect settleRect = new Rect(openRect.x, openRect.y + dampedBounce, openRect.width, openRect.height);
                    if (openDossierTexture != null)
                    {
                        GUI.DrawTexture(settleRect, openDossierTexture, ScaleMode.ScaleToFit);
                    }
                    if (targetPhotoTexture != null)
                    {
                        Rect rp = new Rect(
                            settleRect.x + settleRect.width * 0.535f,
                            settleRect.y + settleRect.height * 0.115f,
                            settleRect.width * 0.255f,
                            settleRect.height * 0.68f);
                        float pw = rp.width * 0.76f;
                        float ph = pw * 1.15f;
                        Rect pr = new Rect(rp.x + (rp.width - pw) * 0.5f, rp.y + 8f * s, pw, ph);
                        GUI.color = new Color(0f, 0f, 0f, 0.35f);
                        GUI.DrawTexture(new Rect(pr.x + 6f * s, pr.y + 7f * s, pr.width, pr.height), whiteTex);
                        GUI.color = prev;
                        GUI.DrawTexture(pr, targetPhotoTexture, ScaleMode.StretchToFill);
                    }
                }
            }
            else
            {
                // DossierInspect or DossierConfirmed
                float openW = Mathf.Min(sw * 0.96f, sh * 1.72f);
                float openH = openW * (9f / 16f);
                Rect openRect = new Rect((sw - openW) * 0.5f + shakeOff.x, (sh - openH * 0.96f) + shakeOff.y, openW, openH);

                if (openDossierTexture != null)
                {
                    GUI.DrawTexture(openRect, openDossierTexture, ScaleMode.ScaleToFit);
                }

                // Left Page: Briefing Text (warm manila interior cover above MISSION BRIEF pocket)
                Rect leftPage = new Rect(
                    openRect.x + openRect.width * 0.195f,
                    openRect.y + openRect.height * 0.135f,
                    openRect.width * 0.265f,
                    openRect.height * 0.36f);

                GUI.Label(new Rect(leftPage.x, leftPage.y, leftPage.width, 32f * s), "CLASSIFIED // CONTRACT #04-K", dossierHeaderStyle);
                GUI.color = new Color(0.55f, 0.10f, 0.12f, 0.72f);
                GUI.DrawTexture(new Rect(leftPage.x, leftPage.y + 30f * s, leftPage.width * 0.94f, 2f), whiteTex);
                GUI.color = prev;

                float bodyY = leftPage.y + 42f * s;
                float lineStep = 27f * s;
                float charRate = 55f; // fast crisp typewriter
                int budgetChars = Mathf.FloorToInt(inspectElapsed * charRate);
                int consumed = 0;

                for (int i = 0; i < BriefingLines.Length; i++)
                {
                    string line = BriefingLines[i];
                    if (consumed >= budgetChars) break;
                    int avail = Mathf.Min(line.Length, budgetChars - consumed);
                    string shown = avail < line.Length ? line.Substring(0, avail) : line;
                    consumed += line.Length + 3;

                    GUIStyle st = i >= 4 ? dossierSubStyle : dossierBodyStyle;
                    GUI.Label(new Rect(leftPage.x, bodyY + i * lineStep, leftPage.width, lineStep + 6f), shown, st);
                }

                // Right Page: Target Surveillance Portrait + Escort Note + ELIMINATE Stamp
                Rect rightPage = new Rect(
                    openRect.x + openRect.width * 0.535f,
                    openRect.y + openRect.height * 0.115f,
                    openRect.width * 0.255f,
                    openRect.height * 0.68f);

                float photoW = rightPage.width * 0.76f;
                float photoH = photoW * 1.15f;
                Rect photoRect = new Rect(
                    rightPage.x + (rightPage.width - photoW) * 0.5f,
                    rightPage.y + 8f * s,
                    photoW,
                    photoH);

                // Drop shadow under surveillance photo
                GUI.color = new Color(0f, 0f, 0f, 0.35f);
                GUI.DrawTexture(new Rect(photoRect.x + 6f * s, photoRect.y + 7f * s, photoRect.width, photoRect.height), whiteTex);
                GUI.color = prev;

                if (targetPhotoTexture != null)
                {
                    if (currentState == ScreenState.DossierConfirmed)
                    {
                        GUI.color = new Color(0.55f, 0.62f, 0.68f, 1f);
                    }
                    GUI.DrawTexture(photoRect, targetPhotoTexture, ScaleMode.StretchToFill);
                    GUI.color = prev;
                }

                hoveringTargetPhoto = currentState == ScreenState.DossierInspect && photoRect.Contains(guiMouse);
                if (hoveringTargetPhoto && !wasHoveringTarget)
                {
                    PlaySfx(clipHoverTick, 0.5f);
                }
                wasHoveringTarget = hoveringTargetPhoto;

                // Surveillance caption strip under photo
                GUI.Label(new Rect(photoRect.x, photoRect.yMax + 6f * s, photoRect.width, 24f * s),
                    "CAM-04 // 제4 군수공장장 (TARGET)", dossierSubStyle);

                // Escort Mech miniature tag on bottom-left of right page
                if (escortPhotoSprite != null && escortPhotoSprite.texture != null)
                {
                    Rect escortCard = new Rect(rightPage.x + 8f * s, photoRect.yMax + 34f * s, 244f * s, 88f * s);
                    GUI.color = new Color(0.09f, 0.11f, 0.14f, 0.94f);
                    GUI.DrawTexture(escortCard, whiteTex);
                    GUI.color = new Color(0.92f, 0.34f, 0.22f, 0.92f);
                    GUI.DrawTexture(new Rect(escortCard.x, escortCard.y, escortCard.width, 2.5f * s), whiteTex);
                    GUI.color = prev;

                    Rect iconBox = new Rect(escortCard.x + 8f * s, escortCard.y + 8f * s, 76f * s, 72f * s);
                    Rect sr = escortPhotoSprite.rect;
                    Texture2D st = escortPhotoSprite.texture;
                    Rect uv = new Rect(sr.x / st.width, sr.y / st.height, sr.width / st.width, sr.height / st.height);
                    GUI.DrawTextureWithTexCoords(iconBox, st, uv);

                    GUI.Label(new Rect(escortCard.x + 92f * s, escortCard.y + 12f * s, 144f * s, 64f * s),
                        "ESCORT // MK-IV\nHEAVY MECH", escortLabelStyle);
                }

                // Crimson ELIMINATE stamp
                if (stampSlammed)
                {
                    float bounceT = stampBounceTimer > 0f ? stampBounceTimer / 0.24f : 0f;
                    float stampScale = Mathf.Lerp(1f, 1.95f, bounceT * bounceT);
                    float stampW = 228f * s * stampScale;
                    float stampH = 52f * s * stampScale;
                    Rect stampRect = new Rect(
                        photoRect.xMax - stampW + 18f * s,
                        photoRect.yMax - stampH - 4f * s,
                        stampW,
                        stampH);

                    Matrix4x4 oldMat = GUI.matrix;
                    GUIUtility.RotateAroundPivot(-11f, stampRect.center);

                    GUI.color = new Color(0.75f, 0.08f, 0.10f, 0.88f);
                    GUI.DrawTexture(new Rect(stampRect.x, stampRect.y, stampRect.width, 3f * s), whiteTex);
                    GUI.DrawTexture(new Rect(stampRect.x, stampRect.yMax - 3f * s, stampRect.width, 3f * s), whiteTex);
                    GUI.DrawTexture(new Rect(stampRect.x, stampRect.y, 3f * s, stampRect.height), whiteTex);
                    GUI.DrawTexture(new Rect(stampRect.xMax - 3f * s, stampRect.y, 3f * s, stampRect.height), whiteTex);
                    GUI.color = prev;

                    GUI.Label(stampRect, currentState == ScreenState.DossierConfirmed ? "CONFIRMED" : "ELIMINATE", stampStyle);
                    GUI.matrix = oldMat;
                }

                // Diagonal cyan katana slash across Target Photo upon confirmation!
                if (currentState == ScreenState.DossierConfirmed && slashProgress > 0f)
                {
                    Vector2 start = new Vector2(photoRect.x - 24f * s, photoRect.yMax + 14f * s);
                    Vector2 end = new Vector2(photoRect.xMax + 24f * s, photoRect.y - 14f * s);
                    Vector2 curEnd = Vector2.Lerp(start, end, slashProgress);
                    Vector2 delta = curEnd - start;
                    float len = delta.magnitude;
                    float ang = Mathf.Atan2(delta.y, delta.x) * Mathf.Rad2Deg;

                    Matrix4x4 oldMat = GUI.matrix;
                    GUIUtility.RotateAroundPivot(ang, start);
                    GUI.color = new Color(0.20f, 0.98f, 1.0f, 0.96f);
                    GUI.DrawTexture(new Rect(start.x, start.y - 5f * s, len, 10f * s), whiteTex);
                    GUI.color = new Color(1f, 1f, 1f, 0.95f);
                    GUI.DrawTexture(new Rect(start.x, start.y - 2f * s, len, 4f * s), whiteTex);
                    GUI.color = prev;
                    GUI.matrix = oldMat;
                }

                if (currentState == ScreenState.DossierInspect)
                {
                    DrawBottomPromptBar(sw, sh, s, "[ 좌클릭 / SPACE ]  타겟 확인 및 작전 개시     |     [ ESC ]  타이틀로");
                }
            }

            wasHoveringTarget = hoveringTargetPhoto;
        }

        private void DrawBottomPromptBar(float sw, float sh, float s, string text)
        {
            float barW = 640f * s;
            float barH = 38f * s;
            Rect bar = new Rect((sw - barW) * 0.5f, sh - 52f * s, barW, barH);
            Color prev = GUI.color;
            GUI.color = new Color(0.04f, 0.05f, 0.08f, 0.88f);
            GUI.DrawTexture(bar, whiteTex);
            GUI.color = new Color(0.20f, 0.92f, 1f, 0.7f);
            GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width, 2f), whiteTex);
            GUI.color = prev;
            GUI.Label(bar, text, promptStyle);
        }

        private void DrawCrosshairCursor(float s)
        {
            Texture2D tex = wasHoveringTarget && crosshairLockTexture != null
                ? crosshairLockTexture
                : crosshairNormalTexture;
            if (tex == null) return;

            Vector2 m = GetGuiMousePos();
            float sz = (wasHoveringTarget ? 44f : 36f) * s;
            Rect r = new Rect(m.x - sz * 0.5f, m.y - sz * 0.5f, sz, sz);
            Color prev = GUI.color;
            GUI.color = wasHoveringTarget ? new Color(1f, 0.35f, 0.35f, 1f) : new Color(0.35f, 0.98f, 1f, 0.95f);
            GUI.DrawTexture(r, tex, ScaleMode.ScaleToFit);
            GUI.color = prev;
        }

        private void DrawTextureAspectFill(Rect target, Texture2D tex)
        {
            float texRatio = (float)tex.width / Mathf.Max(1, tex.height);
            float rectRatio = target.width / Mathf.Max(1f, target.height);
            Rect draw = target;
            if (rectRatio > texRatio)
            {
                float h = target.width / texRatio;
                draw = new Rect(target.x, target.y + (target.height - h) * 0.5f, target.width, h);
            }
            else
            {
                float w = target.height * texRatio;
                draw = new Rect(target.x + (target.width - w) * 0.5f, target.y, w, target.height);
            }
            GUI.DrawTexture(draw, tex, ScaleMode.StretchToFill);
        }

        private Vector2 GetNormalizedMouse()
        {
            if (Mouse.current == null) return new Vector2(0.5f, 0.5f);
            Vector2 p = Mouse.current.position.ReadValue();
            return new Vector2(Mathf.Clamp01(p.x / Mathf.Max(1, Screen.width)), Mathf.Clamp01(p.y / Mathf.Max(1, Screen.height)));
        }

        private Vector2 GetGuiMousePos()
        {
            if (Mouse.current == null) return new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Vector2 p = Mouse.current.position.ReadValue();
            return new Vector2(p.x, Screen.height - p.y);
        }

        private bool WasLeftMousePressed()
        {
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        }

        private bool WasConfirmKeyPressed()
        {
            if (Keyboard.current == null) return false;
            return Keyboard.current.spaceKey.wasPressedThisFrame ||
                   Keyboard.current.enterKey.wasPressedThisFrame ||
                   Keyboard.current.numpadEnterKey.wasPressedThisFrame;
        }

        private bool WasCancelKeyPressed()
        {
            return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        }

        private void QuitGame()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void EnsureRuntimeTextures()
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply();
            }
            if (scanlineTex == null)
            {
                scanlineTex = new Texture2D(1, 4, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Repeat
                };
                scanlineTex.SetPixels(new[]
                {
                    new Color(0f, 0f, 0f, 0.65f),
                    new Color(0f, 0f, 0f, 0.25f),
                    new Color(0f, 0f, 0f, 0f),
                    new Color(0f, 0f, 0f, 0f)
                });
                scanlineTex.Apply();
            }
        }

        private void EnsureAudio()
        {
            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null) sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_UI");

            clipHoverTick = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiClick) ?? BuildTone("TitleHover", 920f, 1180f, 0.035f, 0.16f, 0.1f);
            clipClickConfirm = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiClick) ?? BuildTone("TitleConfirm", 540f, 880f, 0.08f, 0.28f, 0.15f);
            clipDeskThud = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiDeskThud) ?? BuildTone("DeskThud", 140f, 45f, 0.14f, 0.45f, 0.55f);
            clipPaperFlip = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiPaperFlip) ?? BuildTone("PaperFlip", 420f, 200f, 0.42f, 0.28f, 0.85f);
            clipStampSlam = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiStampSlam) ?? BuildTone("StampSlam", 180f, 52f, 0.16f, 0.52f, 0.65f);
            clipSlashDraw = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.KatanaSlash1) ?? BuildTone("SlashDraw", 1450f, 340f, 0.22f, 0.48f, 0.6f);
        }

        private void PlaySfx(AudioClip clip, float volume)
        {
            if (sfxSource != null && clip != null)
            {
                sfxSource.PlayOneShot(clip, volume * GameSettingsManager.EffectiveSfxGain);
            }
        }

        private static AudioClip BuildTone(string name, float f0, float f1, float dur, float gain, float noiseMix)
        {
            int sr = 22050;
            int n = Mathf.Max(64, Mathf.RoundToInt(sr * dur));
            float[] data = new float[n];
            uint seed = 0x9E3779B9u;
            float phase = 0f;
            for (int i = 0; i < n; i++)
            {
                float t = (float)i / n;
                float freq = Mathf.Lerp(f0, f1, t);
                phase += (2f * Mathf.PI * freq) / sr;
                seed ^= seed << 13; seed ^= seed >> 17; seed ^= seed << 5;
                float rnd = ((seed & 0xFFFF) / 32768f) - 1f;
                float env = (1f - t) * (1f - t);
                data[i] = Mathf.Clamp((Mathf.Sin(phase) * (1f - noiseMix) + rnd * noiseMix) * env * gain, -1f, 1f);
            }
            AudioClip c = AudioClip.Create(name, n, 1, sr, false);
            c.SetData(data, 0);
            return c;
        }

        private void EnsureStyles(float uiScale)
        {
            int s = Mathf.RoundToInt(uiScale * 100f);
            if (titleMainStyle != null && cachedStyleScaleKey == s) return;
            cachedStyleScaleKey = s;
            float f = s / 100f;

            titleMainStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(82 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            titleMainStyle.normal.textColor = new Color(0.92f, 0.98f, 1f, 1f);

            titleSubStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetMonoFont(Mathf.RoundToInt(14 * f)),
                fontSize = Mathf.RoundToInt(14 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            titleSubStyle.normal.textColor = new Color(0.95f, 0.24f, 0.56f, 0.96f);

            menuBtnStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(25 * f)),
                fontSize = Mathf.RoundToInt(25 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            menuBtnStyle.normal.textColor = new Color(0.68f, 0.76f, 0.86f, 0.92f);

            menuBtnHoverStyle = new GUIStyle(menuBtnStyle)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(27 * f)),
                fontSize = Mathf.RoundToInt(27 * f)
            };
            menuBtnHoverStyle.normal.textColor = new Color(0.32f, 0.98f, 1f, 1f);

            panelHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(18 * f)),
                fontSize = Mathf.RoundToInt(18 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            panelHeaderStyle.normal.textColor = new Color(0.30f, 0.95f, 1f, 1f);

            panelBodyStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(17 * f)),
                fontSize = Mathf.RoundToInt(17 * f),
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            panelBodyStyle.normal.textColor = new Color(0.88f, 0.92f, 0.96f, 1f);

            dossierHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(22 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            dossierHeaderStyle.normal.textColor = new Color(0.55f, 0.08f, 0.10f, 1f);

            dossierBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(20 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            dossierBodyStyle.normal.textColor = new Color(0.14f, 0.12f, 0.10f, 1f);

            dossierLeftHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(20 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            dossierLeftHeaderStyle.normal.textColor = new Color(0.95f, 0.30f, 0.32f, 1f);

            dossierLeftBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(17 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            dossierLeftBodyStyle.normal.textColor = new Color(0.93f, 0.90f, 0.82f, 1f);

            dossierLeftSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(15 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            dossierLeftSubStyle.normal.textColor = new Color(0.74f, 0.82f, 0.88f, 0.96f);

            dossierSubStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(17 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft,
                wordWrap = true
            };
            dossierSubStyle.normal.textColor = new Color(0.24f, 0.20f, 0.17f, 0.95f);

            escortLabelStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(15 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            escortLabelStyle.normal.textColor = new Color(0.95f, 0.72f, 0.42f, 1f);

            stampStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(27 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = false
            };
            stampStyle.normal.textColor = new Color(0.76f, 0.08f, 0.10f, 0.92f);

            promptStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(18 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };
            promptStyle.normal.textColor = new Color(0.78f, 0.96f, 1f, 0.92f);

            titleFooterStyle = new GUIStyle(promptStyle)
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
        }
    }
}
