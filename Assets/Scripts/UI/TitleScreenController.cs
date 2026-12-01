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

        [Header("Scene Routing")]
        [SerializeField] private string firstStageSceneName = "01_Slum_Early";
        [SerializeField] private string[] stageSceneNames = new[]
        {
            "01_Slum_Early",
            "02_Slum_Late",
            "03_Factory_Lower",
            "04_Factory_Upper",
            "05_Boss_Prototype"
        };
        [SerializeField] private string[] stageDisplayNames = new[]
        {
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
        [SerializeField] private Texture2D openDossierTexture;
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
        private bool showControls;
        private int hoveredMenuId = -1;
        private int selectedMenuIndex = 0;
        private bool wasHoveringTarget;
        private readonly Rect[] menuItemRects = new Rect[4];
        private Rect[] stageItemRects = Array.Empty<Rect>();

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
        private GUIStyle dossierSubStyle;
        private GUIStyle escortLabelStyle;
        private GUIStyle stampStyle;
        private GUIStyle promptStyle;
        private GUIStyle titleFooterStyle;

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

            var crowObj = GameObject.Find("Title_CROW_Actor");
            if (crowObj != null)
            {
                var anim = crowObj.GetComponent<Animator>();
                if (anim != null) anim.SetBool("IsGrounded", true);
            }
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
                        showStageSelect = false;
                        showControls = false;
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
                    dossierOpenProgress = Mathf.Clamp01(stateTimer / 0.85f);
                    if (dossierOpenProgress >= 1f)
                    {
                        inspectElapsed = 0f;
                        stampSlammed = false;
                        deskShakeTimer = 0.08f;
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
            if (Keyboard.current != null && !showStageSelect && !showControls)
            {
                if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.sKey.wasPressedThisFrame)
                {
                    selectedMenuIndex = (selectedMenuIndex + 1) % 4;
                    PlaySfx(clipHoverTick, 0.45f);
                }
                else if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame)
                {
                    selectedMenuIndex = (selectedMenuIndex + 3) % 4;
                    PlaySfx(clipHoverTick, 0.45f);
                }
            }

            Vector2 guiMouse = GetGuiMousePos();
            int clickedMain = -1;
            for (int i = 0; i < menuItemRects.Length; i++)
            {
                if (menuItemRects[i].width > 0f && menuItemRects[i].Contains(guiMouse))
                {
                    selectedMenuIndex = i;
                    if (leftClick) clickedMain = i;
                }
            }

            if (showStageSelect && leftClick && stageItemRects != null)
            {
                for (int i = 0; i < stageItemRects.Length && i < stageSceneNames.Length; i++)
                {
                    if (stageItemRects[i].width > 0f && stageItemRects[i].Contains(guiMouse))
                    {
                        JumpToStage(stageSceneNames[i]);
                        return;
                    }
                }
            }

            int activated = clickedMain;
            if (activated < 0 && spaceOrEnter && !showStageSelect && !showControls)
            {
                activated = selectedMenuIndex;
            }

            switch (activated)
            {
                case 0:
                    BeginNewGameBriefing();
                    break;
                case 1:
                    PlaySfx(clipClickConfirm, 0.7f);
                    showStageSelect = !showStageSelect;
                    showControls = false;
                    break;
                case 2:
                    PlaySfx(clipClickConfirm, 0.7f);
                    showControls = !showControls;
                    showStageSelect = false;
                    break;
                case 3:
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
            showControls = false;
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
            string target = string.IsNullOrEmpty(pendingTargetScene) ? firstStageSceneName : pendingTargetScene;
            Cursor.visible = true;
            SceneManager.LoadScene(target);
        }

        private void OnGUI()
        {
            EnsureStyles();

            float sw = Screen.width;
            float sh = Screen.height;
            float uiScale = Mathf.Clamp(sh / 1080f, 0.55f, 1.5f);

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
            if (scanlineTex != null)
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
            float logoW = Mathf.Min(sw * 0.48f, 760f * s);
            float logoH = titleLogoTexture != null
                ? logoW * ((float)titleLogoTexture.height / Mathf.Max(1, titleLogoTexture.width))
                : 180f * s;
            float logoX = 76f * s;
            float logoY = 58f * s;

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
            float btnX = logoX + 16f * s;
            float btnY = subY + 62f * s;
            float btnW = 330f * s;
            float btnH = 48f * s;
            float gap = 10f * s;

            int newHover = -1;
            Vector2 guiMouse = GetGuiMousePos();

            void DrawNeonItem(int id, string label, float yOffset)
            {
                Rect r = new Rect(btnX, btnY + yOffset, btnW, btnH);
                menuItemRects[id] = r;
                bool mouseHover = currentState == ScreenState.TitleMenu && r.Contains(guiMouse);
                if (mouseHover)
                {
                    newHover = id;
                }
                bool active = mouseHover || (!showStageSelect && !showControls && selectedMenuIndex == id);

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
            }

            DrawNeonItem(0, "NEW GAME", 0f);
            DrawNeonItem(1, showStageSelect ? "STAGE SELECT  ▲" : "STAGE SELECT  ▼", (btnH + gap) * 1f);
            DrawNeonItem(2, showControls ? "CONTROLS  ▲" : "CONTROLS  ▼", (btnH + gap) * 2f);
            DrawNeonItem(3, "EXIT", (btnH + gap) * 3f);

            // Compact floating modal card when Stage Select / Controls open
            if (showStageSelect)
            {
                float px = btnX;
                float py = btnY + (btnH + gap) * 4f + 10f * s;
                float pw = 380f * s;
                float rowH = 38f * s;
                float ph = 46f * s + stageSceneNames.Length * (rowH + 6f * s);
                GUI.color = new Color(0.03f, 0.04f, 0.08f, 0.88f);
                GUI.DrawTexture(new Rect(px, py, pw, ph), whiteTex);
                GUI.color = new Color(0.95f, 0.14f, 0.48f, 0.85f);
                GUI.DrawTexture(new Rect(px, py, pw, 2f), whiteTex);
                GUI.color = prev;
                GUI.Label(new Rect(px + 14f * s, py + 8f * s, pw - 24f * s, 28f * s), "SELECT SECTOR", panelHeaderStyle);

                if (stageItemRects == null || stageItemRects.Length != stageSceneNames.Length)
                {
                    stageItemRects = new Rect[stageSceneNames.Length];
                }
                for (int i = 0; i < stageSceneNames.Length; i++)
                {
                    Rect sr = new Rect(px + 12f * s, py + 40f * s + i * (rowH + 6f * s), pw - 24f * s, rowH);
                    stageItemRects[i] = sr;
                    bool sHover = sr.Contains(guiMouse);
                    if (sHover) newHover = 10 + i;
                    GUI.color = sHover ? new Color(0.12f, 0.42f, 0.50f, 0.85f) : new Color(0.07f, 0.09f, 0.14f, 0.75f);
                    GUI.DrawTexture(sr, whiteTex);
                    GUI.color = prev;
                    string label = i < stageDisplayNames.Length ? stageDisplayNames[i] : stageSceneNames[i];
                    GUI.Label(new Rect(sr.x + 12f * s, sr.y, sr.width - 16f * s, sr.height), label, panelBodyStyle);
                }
            }
            else if (showControls)
            {
                float px = btnX;
                float py = btnY + (btnH + gap) * 4f + 10f * s;
                float pw = 450f * s;
                float ph = 224f * s;
                GUI.color = new Color(0.03f, 0.04f, 0.08f, 0.88f);
                GUI.DrawTexture(new Rect(px, py, pw, ph), whiteTex);
                GUI.color = new Color(0.18f, 0.96f, 1.0f, 0.85f);
                GUI.DrawTexture(new Rect(px, py, pw, 2f), whiteTex);
                GUI.color = prev;
                GUI.Label(new Rect(px + 14f * s, py + 10f * s, pw - 24f * s, 28f * s), "CONTROLS", panelHeaderStyle);
                GUI.Label(new Rect(px + 16f * s, py + 44f * s, pw - 28f * s, ph - 52f * s),
                    "A / D          이동\n" +
                    "W / SPACE      점프 · 벽 연속 점프\n" +
                    "S + A/D        회피 대시   |   단독 S : 웅크리기/하강\n" +
                    "좌클릭         근접 베기 · 적 탄환 반사 · 기믹 파괴\n" +
                    "우클릭         일섬 (Dash Slash 조준 슬로우 & 돌진)\n" +
                    "Q              오버로드 (체력 1 소모, 가드/탄 무시 폭주)",
                    panelBodyStyle);
            }

            if (newHover != -1 && newHover != hoveredMenuId)
            {
                PlaySfx(clipHoverTick, 0.45f);
            }
            hoveredMenuId = newHover;

            GUI.Label(new Rect(btnX, sh - 44f * s, 760f * s, 28f * s),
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
                // 실제 책/서류철을 척추(중앙) 기준으로 오른쪽에서 왼쪽으로 젖혀 여는 3단계 연출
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
                float spineX = openRect.x + openRect.width * 0.50f;

                if (p < 0.28f)
                {
                    // Stage 1: 닫힌 서류철을 오른손으로 살짝 들어 올리며 중앙-우측 위치로 정렬
                    float u = p / 0.28f;
                    float smoothU = u * u * (3f - 2f * u);
                    float startX = (sw - closedW) * 0.5f;
                    float targetX = spineX - closedW * 0.08f;
                    float liftY = Mathf.Sin(smoothU * Mathf.PI * 0.5f) * 18f * s;
                    float scaleBoost = Mathf.Lerp(1.0f, 1.04f, smoothU);
                    float curW = closedW * scaleBoost;
                    float curH = closedH * scaleBoost;
                    Rect r = new Rect(Mathf.Lerp(startX, targetX, smoothU) + shakeOff.x, (sh - curH * 0.97f) - liftY + shakeOff.y, curW, curH);
                    if (closedDossierTexture != null)
                    {
                        GUI.DrawTexture(r, closedDossierTexture, ScaleMode.StretchToFill);
                    }
                }
                else if (p < 0.76f)
                {
                    // Stage 2: 표지가 중앙 척추를 축으로 오른쪽에서 왼쪽으로 180도 회전하며 속지·사진 공개
                    float flipT = (p - 0.28f) / 0.48f; // 0 -> 1
                    float angle = flipT * Mathf.PI;
                    float cosA = Mathf.Cos(angle); // +1 -> 0 -> -1

                    // 바닥 쪽 열린 서류철 오른쪽 페이지 + 타겟 사진 미리 노출
                    if (openDossierTexture != null)
                    {
                        Rect rightBase = new Rect(spineX, openRect.y, openRect.width * 0.5f, openRect.height);
                        GUI.DrawTextureWithTexCoords(rightBase, openDossierTexture, new Rect(0.5f, 0f, 0.5f, 1f));
                    }

                    // 타겟 사진 (오른쪽 페이지 위에 미리 자리 잡고 있음, 표지 그림자 걷힘)
                    if (targetPhotoTexture != null && flipT > 0.10f)
                    {
                        Rect rp = new Rect(openRect.x + openRect.width * 0.53f, openRect.y + openRect.height * 0.13f, openRect.width * 0.29f, openRect.height * 0.70f);
                        float pw = rp.width * 0.78f;
                        float ph = pw * 1.18f;
                        Rect pr = new Rect(rp.x + (rp.width - pw) * 0.5f, rp.y + 10f * s, pw, ph);
                        float revealA = Mathf.Clamp01((flipT - 0.10f) / 0.42f);
                        GUI.color = new Color(1f, 1f, 1f, revealA);
                        GUI.DrawTexture(pr, targetPhotoTexture, ScaleMode.StretchToFill);
                        GUI.color = prev;
                    }

                    // 회전하는 표지 판넬 (서류철 속지 크기에 딱 맞춤)
                    float leafMaxW = openRect.width * 0.34f;
                    float leafW = Mathf.Max(6f * s, Mathf.Abs(cosA) * leafMaxW);
                    float leafH = openRect.height * 0.83f;
                    float leafY = openRect.y + openRect.height * 0.088f - Mathf.Sin(angle) * 20f * s;

                    if (cosA >= 0f)
                    {
                        Rect coverLeaf = new Rect(spineX, leafY, leafW, leafH);
                        GUI.color = new Color(0.76f, 0.62f, 0.42f, 0.96f);
                        GUI.DrawTexture(new Rect(coverLeaf.x - 2f, coverLeaf.y - 2f, coverLeaf.width + 4f, coverLeaf.height + 4f), whiteTex);
                        GUI.color = new Color(0.18f, 0.20f, 0.24f, 0.98f);
                        GUI.DrawTexture(coverLeaf, whiteTex);
                        GUI.color = new Color(0.55f, 0.12f, 0.14f, 0.95f);
                        GUI.DrawTexture(new Rect(coverLeaf.x, coverLeaf.y + coverLeaf.height * 0.45f, coverLeaf.width, coverLeaf.height * 0.08f), whiteTex);
                        GUI.color = new Color(0f, 0f, 0f, 0.42f * (1f - flipT));
                        GUI.DrawTexture(new Rect(coverLeaf.xMax, coverLeaf.y, 16f * s, coverLeaf.height), whiteTex);
                        GUI.color = prev;
                    }
                    else
                    {
                        Rect flippedLeaf = new Rect(spineX - leafW, leafY, leafW, leafH);
                        float shade = Mathf.Lerp(0.65f, 0.96f, -cosA);
                        GUI.color = new Color(0.84f * shade, 0.77f * shade, 0.63f * shade, 0.95f);
                        GUI.DrawTexture(flippedLeaf, whiteTex);
                        GUI.color = prev;

                        // 왼손과 왼쪽 폴더가 넘어온 페이지 위에서 자연스럽게 잡도록 오버레이
                        if (openDossierTexture != null && flipT > 0.48f)
                        {
                            float leftAlpha = Mathf.Clamp01((flipT - 0.48f) / 0.36f);
                            GUI.color = new Color(1f, 1f, 1f, leftAlpha);
                            Rect leftBase = new Rect(openRect.x, openRect.y, openRect.width * 0.5f, openRect.height);
                            GUI.DrawTextureWithTexCoords(leftBase, openDossierTexture, new Rect(0f, 0f, 0.5f, 1f));
                            GUI.color = prev;
                        }
                    }
                }
                else
                {
                    // Stage 3: 양손으로 서류철을 완전히 펼쳐 책상 위에 탁 내려놓는 정착 바운스
                    float settleU = (p - 0.76f) / 0.24f;
                    float bounceY = Mathf.Sin(settleU * Mathf.PI) * 10f * s;
                    Rect settleRect = new Rect(openRect.x, openRect.y + bounceY, openRect.width, openRect.height);
                    if (openDossierTexture != null)
                    {
                        GUI.DrawTexture(settleRect, openDossierTexture, ScaleMode.ScaleToFit);
                    }
                    if (targetPhotoTexture != null)
                    {
                        Rect rp = new Rect(settleRect.x + settleRect.width * 0.53f, settleRect.y + settleRect.height * 0.13f, settleRect.width * 0.29f, settleRect.height * 0.70f);
                        float pw = rp.width * 0.78f;
                        float ph = pw * 1.18f;
                        Rect pr = new Rect(rp.x + (rp.width - pw) * 0.5f, rp.y + 10f * s, pw, ph);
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

                // Left Page: Briefing Text
                Rect leftPage = new Rect(
                    openRect.x + openRect.width * 0.18f,
                    openRect.y + openRect.height * 0.14f,
                    openRect.width * 0.28f,
                    openRect.height * 0.68f);

                GUI.Label(new Rect(leftPage.x, leftPage.y, leftPage.width, 36f * s), "CLASSIFIED // CONTRACT #04-K", dossierHeaderStyle);
                GUI.color = new Color(0.32f, 0.26f, 0.20f, 0.65f);
                GUI.DrawTexture(new Rect(leftPage.x, leftPage.y + 34f * s, leftPage.width * 0.92f, 2f), whiteTex);
                GUI.color = prev;

                float bodyY = leftPage.y + 52f * s;
                float lineStep = 34f * s;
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
                    openRect.x + openRect.width * 0.53f,
                    openRect.y + openRect.height * 0.13f,
                    openRect.width * 0.29f,
                    openRect.height * 0.70f);

                float photoW = rightPage.width * 0.78f;
                float photoH = photoW * 1.18f;
                Rect photoRect = new Rect(
                    rightPage.x + (rightPage.width - photoW) * 0.5f,
                    rightPage.y + 10f * s,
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

            clipHoverTick = BuildTone("TitleHover", 920f, 1180f, 0.035f, 0.16f, 0.1f);
            clipClickConfirm = BuildTone("TitleConfirm", 540f, 880f, 0.08f, 0.28f, 0.15f);
            clipDeskThud = BuildTone("DeskThud", 140f, 45f, 0.14f, 0.45f, 0.55f);
            clipPaperFlip = BuildTone("PaperFlip", 420f, 220f, 0.18f, 0.30f, 0.85f);
            clipStampSlam = BuildTone("StampSlam", 180f, 52f, 0.16f, 0.52f, 0.65f);
            clipSlashDraw = BuildTone("SlashDraw", 1450f, 340f, 0.22f, 0.48f, 0.6f);
        }

        private void PlaySfx(AudioClip clip, float volume)
        {
            if (sfxSource != null && clip != null)
            {
                sfxSource.PlayOneShot(clip, volume);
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

        private void EnsureStyles()
        {
            if (titleMainStyle != null) return;
            int s = Mathf.RoundToInt(Mathf.Clamp(Screen.height / 1080f, 0.55f, 1.5f) * 100f);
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
                fontSize = Mathf.RoundToInt(15 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            titleSubStyle.normal.textColor = new Color(0.95f, 0.24f, 0.56f, 0.96f);

            menuBtnStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(25 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            menuBtnStyle.normal.textColor = new Color(0.68f, 0.76f, 0.86f, 0.92f);

            menuBtnHoverStyle = new GUIStyle(menuBtnStyle)
            {
                fontSize = Mathf.RoundToInt(27 * f)
            };
            menuBtnHoverStyle.normal.textColor = new Color(0.32f, 0.98f, 1f, 1f);

            panelHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(18 * f),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            panelHeaderStyle.normal.textColor = new Color(0.30f, 0.95f, 1f, 1f);

            panelBodyStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.RoundToInt(18 * f),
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
