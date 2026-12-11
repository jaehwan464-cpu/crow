using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using CROW.Boss;
using CROW.Combat;
using CROW.Enemy;
using CROW.Player;

namespace CROW.UI
{
    /// <summary>
    /// 인게임 전체 루프를 관장하는 사이버네틱 느와르 UI 컨트롤러:
    /// - ESC 일시정지 메뉴 (재개 / 구역 재시작 / 옵션 / 타이틀 복귀)
    /// - 플레이어 사망 시 기체 셧다운 암전 → 시안 바이저 재기동(REBOOT) 체크포인트 복귀 연출
    /// - 스테이지 간 네온 슬래시 씬 전환 커튼
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class KatanaGameLoopUI : MonoBehaviour
    {
        public static KatanaGameLoopUI Instance { get; private set; }

        public enum DeathSequencePhase
        {
            None = 0,
            ShuttingDown = 1,
            BlackHold = 2,
            Rebooting = 3
        }

        private enum TransitionPhase
        {
            None = 0,
            FadingOut = 1,
            FadingIn = 2
        }

        private const string TitleSceneName = "00_Title";
        private static readonly string[] PauseMenuLabels =
        {
            "RESUME  //  작전 재개",
            "RESTART SECTOR  //  구역 재시작",
            "OPTIONS  //  환경 설정",
            "RETURN TO TITLE  //  타이틀로 이동"
        };

        private bool isPaused;
        private bool showingOptions;
        private int selectedPauseIndex;
        private float prePauseTimeScale = 1f;
        private float pauseOpenAnim;
        private float stageElapsedTimer;
        private int stageDeathCount;

        private DeathSequencePhase deathPhase;
        private float deathTimer;
        private Action pendingResetCallback;
        private bool deathResetExecuted;

        private TransitionPhase transitionPhase;
        private float transitionProgress;
        private string pendingTargetScene;

        private readonly Rect[] pauseItemRects = new Rect[4];
        private int suppressGameplayClickFrames;
        private bool evaluatedInitialScene;
        private static bool pendingWarpToEndingOnLoad;

        private bool isMissionIntroActive;
        private float missionIntroTimer;
        private string missionCodeTag = string.Empty;
        private string missionStageTitle = string.Empty;
        private string missionObjectiveText = string.Empty;
        private string lastBriefedChapterScene = string.Empty;

        private Texture2D whiteTex;
        private Texture2D scanlineTex;
        private AudioSource uiAudio;
        private AudioClip clipTick;
        private AudioClip clipConfirm;
        private AudioClip clipPause;
        private AudioClip clipPowerDown;
        private AudioClip clipRebootChime;
        private AudioClip clipSlashWipe;

        private GUIStyle osdStyle;
        private GUIStyle pauseTitleStyle;
        private GUIStyle pauseItemStyle;
        private GUIStyle pauseItemHoverStyle;
        private GUIStyle shutdownHeaderStyle;
        private GUIStyle shutdownSubStyle;
        private GUIStyle briefingTitleStyle;
        private GUIStyle briefingObjectiveStyle;
        private int cachedStyleScale = -1;

        public static bool IsPaused => Instance != null && Instance.isPaused;
        public static bool IsDeathRewindActive => Instance != null && Instance.deathPhase != DeathSequencePhase.None;
        public static bool IsTransitioning => Instance != null && Instance.transitionPhase != TransitionPhase.None;
        public static bool IsMissionIntroActive => Instance != null && Instance.isMissionIntroActive;
        public static bool IsBlockingGameplayInput => IsPaused || IsDeathRewindActive || IsTransitioning || IsMissionIntroActive;
        public static bool SuppressGameplayClickThisFrame => Instance != null && Instance.suppressGameplayClickFrames > 0;
        public float StageElapsedTimer => stageElapsedTimer;
        public int StageDeathCount => stageDeathCount;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void EnsureBootstrapped()
        {
            if (Instance != null) return;
            KatanaGameLoopUI existing = FindFirstObjectByType<KatanaGameLoopUI>();
            if (existing != null)
            {
                Instance = existing;
                DontDestroyOnLoad(existing.gameObject);
                return;
            }

            GameObject go = new GameObject("[KatanaGameLoopUI]");
            Instance = go.AddComponent<KatanaGameLoopUI>();
            DontDestroyOnLoad(go);
        }

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;
            DontDestroyOnLoad(gameObject);

            EnsureResources();
            EnsureAudio();
        }

        private void OnEnable()
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private void OnDisable()
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
        }

        private void OnDestroy()
        {
            if (isPaused)
            {
                Time.timeScale = 1f;
            }
        }

        private void Start()
        {
            if (!evaluatedInitialScene)
            {
                evaluatedInitialScene = true;
                TryStartMissionIntroForScene(SceneManager.GetActiveScene().name);
            }
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            evaluatedInitialScene = true;
            isPaused = false;
            showingOptions = false;
            isMissionIntroActive = false;
            missionIntroTimer = 0f;
            deathPhase = DeathSequencePhase.None;
            deathTimer = 0f;
            pendingResetCallback = null;
            deathResetExecuted = false;
            stageElapsedTimer = 0f;
            stageDeathCount = 0;
            pauseOpenAnim = 0f;
            Time.timeScale = 1f;

            if (scene.name != TitleSceneName)
            {
                GameProgressManager.RecordStageEntered(scene.name);
            }
            else
            {
                lastBriefedChapterScene = string.Empty;
            }

            if (transitionPhase == TransitionPhase.FadingOut)
            {
                transitionPhase = TransitionPhase.FadingIn;
                transitionProgress = 0f;
            }

            if (pendingWarpToEndingOnLoad && scene.name == "05_Boss_Prototype")
            {
                pendingWarpToEndingOnLoad = false;
                isMissionIntroActive = false;
                StartCoroutine(ExecutePendingEndingWarpRoutine());
                return;
            }

            TryStartMissionIntroForScene(scene.name);
        }

        private IEnumerator ExecutePendingEndingWarpRoutine()
        {
            yield return null;
            if (BossRoomEncounterController.Instance != null)
            {
                BossRoomEncounterController.Instance.ForceCompleteForDebugWarp();
            }
            if (FactoryOwnerEndingController.Instance != null)
            {
                FactoryOwnerEndingController.Instance.ForceJumpToEndingConfrontation();
            }
        }

        public static void TriggerWarpToEndingScene()
        {
            if (Instance == null) return;
            Instance.isPaused = false;
            Instance.showingOptions = false;
            Instance.isMissionIntroActive = false;
            Instance.suppressGameplayClickFrames = 2;
            Time.timeScale = 1f;

            string activeName = SceneManager.GetActiveScene().name;
            if (activeName == "05_Boss_Prototype" && FactoryOwnerEndingController.Instance != null)
            {
                if (BossRoomEncounterController.Instance != null)
                {
                    BossRoomEncounterController.Instance.ForceCompleteForDebugWarp();
                }
                FactoryOwnerEndingController.Instance.ForceJumpToEndingConfrontation();
                return;
            }

            Instance.transitionPhase = TransitionPhase.None;
            Instance.transitionProgress = 0f;
            Instance.pendingTargetScene = null;
            pendingWarpToEndingOnLoad = true;
            Instance.ExecuteImmediateSceneLoad("05_Boss_Prototype");
        }

        private void TryStartMissionIntroForScene(string sceneName)
        {
            if (string.Equals(lastBriefedChapterScene, sceneName, StringComparison.Ordinal) ||
                !TryGetMissionBriefing(sceneName, out missionCodeTag, out missionStageTitle, out missionObjectiveText))
            {
                isMissionIntroActive = false;
                if (IsGameplayScene() &&
                    !CROW.Environment.TutorialGateController.IsInCinematicCutscene &&
                    !CROW.Boss.BossRoomEncounterController.IsPreBossRadioCutscene)
                {
                    SetPlayerInputBlocked(false);
                    SyncCursorLockForGameplay();
                }
                return;
            }

            lastBriefedChapterScene = sceneName;
            isMissionIntroActive = true;
            missionIntroTimer = 0f;
            Time.timeScale = 0f;
            SetPlayerInputBlocked(true);
            ReleaseCursorForUi();
        }

        private static bool TryGetMissionBriefing(string sceneName, out string codeTag, out string title, out string objective)
        {
            switch (sceneName)
            {
                case "00_Tutorial_Gate":
                    codeTag = "PROLOGUE  //  SLUM CHECKPOINT";
                    title = "프롤로그 : 슬럼 검문소";
                    objective = "검문소를 돌파하고 슬럼 외곽으로 진입하라";
                    return true;
                case "01_Slum_Early":
                    codeTag = "CHAPTER 01  //  SLUM DISTRICT";
                    title = "챕터 1 : 슬럼 구역";
                    objective = "카르텔 경비망을 돌파해 군수공장 진입로를 확보하라";
                    return true;
                case "03_Factory_Lower":
                    codeTag = "CHAPTER 02  //  MUNITIONS FACTORY";
                    title = "챕터 2 : 제4 군수공장";
                    objective = "군수공장 경비 라인을 돌파해 최상층 격납고로 진입하라";
                    return true;
                case "05_Boss_Prototype":
                    codeTag = "FINAL CHAPTER  //  VIP HANGAR";
                    title = "최종 장 : 격납고 보스";
                    objective = "시제품 병기를 파괴하고 공장주를 처단하라";
                    return true;
                default:
                    codeTag = string.Empty;
                    title = string.Empty;
                    objective = string.Empty;
                    return false;
            }
        }

        private bool IsGameplayScene()
        {
            return SceneManager.GetActiveScene().name != TitleSceneName;
        }

        private bool IsEndingScreenBlockingPause()
        {
            var ending = FactoryOwnerEndingController.Instance;
            if (ending == null) return false;
            return ending.IsOwnerExecuted || ending.IsDialogueActive;
        }

        private void Update()
        {
            float dt = Time.unscaledDeltaTime;

#if UNITY_EDITOR
            if (Keyboard.current != null && Keyboard.current.f7Key.wasPressedThisFrame &&
                !isPaused && deathPhase == DeathSequencePhase.None && transitionPhase == TransitionPhase.None)
            {
                TriggerWarpToEndingScene();
                return;
            }
#endif

            if (IsGameplayScene() && !isPaused && !isMissionIntroActive && deathPhase == DeathSequencePhase.None)
            {
                stageElapsedTimer += dt;
            }

            UpdateTransition(dt);
            UpdateMissionIntro(dt);
            UpdateDeathSequence(dt);
            UpdatePauseInput(dt);
        }

        private void LateUpdate()
        {
            if (suppressGameplayClickFrames > 0)
            {
                suppressGameplayClickFrames--;
            }
        }

        private void UpdateMissionIntro(float dt)
        {
            if (!isMissionIntroActive) return;

            if (Time.timeScale > 0.0001f)
            {
                Time.timeScale = 0f;
            }
            SetPlayerInputBlocked(true);

            if (transitionPhase != TransitionPhase.None) return;

            missionIntroTimer += dt;
            if (missionIntroTimer >= 0.14f && WasLeftMousePressed())
            {
                DismissMissionIntro();
            }
        }

        private void DismissMissionIntro()
        {
            isMissionIntroActive = false;
            missionIntroTimer = 0f;
            suppressGameplayClickFrames = 2;
            Time.timeScale = 1f;
            if (!IsEndingScreenBlockingPause() &&
                !CROW.Environment.TutorialGateController.IsInCinematicCutscene &&
                !CROW.Boss.BossRoomEncounterController.IsPreBossRadioCutscene)
            {
                SetPlayerInputBlocked(false);
            }
            SyncCursorLockForGameplay();
            PlayUiSfx(clipConfirm, 0.82f);
        }

        private void UpdateTransition(float dt)
        {
            if (transitionPhase == TransitionPhase.FadingOut)
            {
                transitionProgress = Mathf.MoveTowards(transitionProgress, 1f, dt * 3.8f);
                if (transitionProgress >= 1f)
                {
                    ExecuteImmediateSceneLoad(pendingTargetScene);
                }
            }
            else if (transitionPhase == TransitionPhase.FadingIn)
            {
                transitionProgress = Mathf.MoveTowards(transitionProgress, 1f, dt * 3.0f);
                if (transitionProgress >= 1f)
                {
                    transitionPhase = TransitionPhase.None;
                    transitionProgress = 0f;
                }
            }
        }

        private void UpdateDeathSequence(float dt)
        {
            if (deathPhase == DeathSequencePhase.ShuttingDown)
            {
                deathTimer += dt;
                if (deathTimer >= 0.58f)
                {
                    deathPhase = DeathSequencePhase.BlackHold;
                    deathTimer = 0f;
                }
            }
            else if (deathPhase == DeathSequencePhase.BlackHold)
            {
                deathTimer += dt;
                if (!deathResetExecuted && deathTimer >= 0.04f)
                {
                    deathResetExecuted = true;
                    pendingResetCallback?.Invoke();
                    pendingResetCallback = null;
                    SetPlayerInputBlocked(true);
                }

                if (deathTimer >= 0.12f)
                {
                    if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
                    {
                        PlayUiSfx(clipConfirm, 0.78f);
                        deathPhase = DeathSequencePhase.None;
                        TransitionToScene(TitleSceneName);
                        return;
                    }

                    bool retryPressed = WasLeftMousePressed() || WasConfirmKeyPressed() ||
                                        (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame);
                    if (retryPressed)
                    {
                        PlayUiSfx(clipRebootChime, 0.88f);
                        deathPhase = DeathSequencePhase.Rebooting;
                        deathTimer = 0f;
                    }
                }
            }
            else if (deathPhase == DeathSequencePhase.Rebooting)
            {
                deathTimer += dt;
                if (deathTimer >= 0.42f)
                {
                    deathPhase = DeathSequencePhase.None;
                    deathTimer = 0f;
                    if (!IsEndingScreenBlockingPause())
                    {
                        SetPlayerInputBlocked(false);
                    }
                    SyncCursorLockForGameplay();
                }
            }
        }

        private void UpdatePauseInput(float dt)
        {
            if (!IsGameplayScene() || transitionPhase != TransitionPhase.None || deathPhase != DeathSequencePhase.None || isMissionIntroActive)
            {
                return;
            }

            bool escPressed = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
            if (escPressed)
            {
                if (!isPaused)
                {
                    if (!IsEndingScreenBlockingPause())
                    {
                        SetPaused(true);
                    }
                    return;
                }

                if (showingOptions)
                {
                    showingOptions = false;
                    GameSettingsManager.Save();
                    PlayUiSfx(clipConfirm, 0.7f);
                    return;
                }

                SetPaused(false);
                return;
            }

            if (!isPaused) return;

            pauseOpenAnim = Mathf.MoveTowards(pauseOpenAnim, 1f, dt * 7.5f);
            if (showingOptions) return;

            if (Keyboard.current != null)
            {
                if (Keyboard.current.downArrowKey.wasPressedThisFrame || Keyboard.current.sKey.wasPressedThisFrame)
                {
                    selectedPauseIndex = (selectedPauseIndex + 1) % PauseMenuLabels.Length;
                    PlayUiSfx(clipTick, 0.45f);
                }
                else if (Keyboard.current.upArrowKey.wasPressedThisFrame || Keyboard.current.wKey.wasPressedThisFrame)
                {
                    selectedPauseIndex = (selectedPauseIndex + PauseMenuLabels.Length - 1) % PauseMenuLabels.Length;
                    PlayUiSfx(clipTick, 0.45f);
                }
            }

            bool leftClick = WasLeftMousePressed();
            Vector2 guiMouse = GetGuiMousePos();
            int clickedIdx = -1;

            for (int i = 0; i < pauseItemRects.Length; i++)
            {
                if (pauseItemRects[i].width > 0f && pauseItemRects[i].Contains(guiMouse))
                {
                    if (selectedPauseIndex != i)
                    {
                        selectedPauseIndex = i;
                        PlayUiSfx(clipTick, 0.42f);
                    }
                    if (leftClick) clickedIdx = i;
                }
            }

            int activated = clickedIdx >= 0 ? clickedIdx : (WasConfirmKeyPressed() ? selectedPauseIndex : -1);
            if (activated >= 0)
            {
                ActivatePauseItem(activated);
            }
        }

        private void ActivatePauseItem(int idx)
        {
            switch (idx)
            {
                case 0: // Resume
                    PlayUiSfx(clipConfirm, 0.75f);
                    SetPaused(false);
                    break;
                case 1: // Restart Checkpoint
                    PlayUiSfx(clipRebootChime, 0.85f);
                    SetPaused(false);
                    TriggerQuickVhsResetFlash();
                    if (SandboxResetController.Instance != null)
                    {
                        SandboxResetController.Instance.ResetSandbox("일시정지 메뉴 재시작");
                    }
                    break;
                case 2: // Options
                    PlayUiSfx(clipConfirm, 0.7f);
                    showingOptions = true;
                    break;
                case 3: // Return to Title
                    PlayUiSfx(clipConfirm, 0.8f);
                    SetPaused(false);
                    TransitionToScene(TitleSceneName);
                    break;
            }
        }

        private void TriggerQuickVhsResetFlash()
        {
            if (deathPhase != DeathSequencePhase.None) return;
            deathPhase = DeathSequencePhase.Rebooting;
            deathTimer = 0f;
            deathResetExecuted = true;
            pendingResetCallback = null;
        }

        public void SetPaused(bool paused)
        {
            if (!IsGameplayScene()) return;
            if (isPaused == paused) return;

            isPaused = paused;
            showingOptions = false;

            if (isPaused)
            {
                prePauseTimeScale = CROW.Environment.TutorialGateController.IsBulletFreezeWaiting
                    ? 0f
                    : (Time.timeScale > 0.001f ? Time.timeScale : 1f);
                Time.timeScale = 0f;
                selectedPauseIndex = 0;
                pauseOpenAnim = 0f;
                SetPlayerInputBlocked(true);
                ReleaseCursorForUi();
                PlayUiSfx(clipPause, 0.72f);
            }
            else
            {
                Time.timeScale = prePauseTimeScale;
                if (!IsEndingScreenBlockingPause() &&
                    !CROW.Environment.TutorialGateController.IsInCinematicCutscene &&
                    !CROW.Boss.BossRoomEncounterController.IsPreBossRadioCutscene)
                {
                    SetPlayerInputBlocked(false);
                }
                suppressGameplayClickFrames = 2;
                SyncCursorLockForGameplay();
                PlayUiSfx(clipPause, 0.6f);
            }
        }

        /// <summary>
        /// PlayerHealth.DeathRoutine 완료 시 호출되어 기체 셧다운 암전 → 체크포인트 복원 → 시안 바이저 재기동 연출을 실행합니다.
        /// </summary>
        public void BeginDeathShutdownSequence(Action resetCallback)
        {
            if (deathPhase != DeathSequencePhase.None)
            {
                resetCallback?.Invoke();
                return;
            }

            if (IsGameplayScene())
            {
                stageDeathCount++;
            }

            if (isPaused) SetPaused(false);

            deathPhase = DeathSequencePhase.ShuttingDown;
            deathTimer = 0f;
            pendingResetCallback = resetCallback;
            deathResetExecuted = false;
            ReleaseCursorForUi();
            PlayUiSfx(clipPowerDown, 0.88f);
        }

        /// <summary>
        /// 네온 슬래시/VHS 와이프 커튼과 함께 대상 씬으로 부드럽게 전환합니다.
        /// </summary>
        public void TransitionToScene(string targetScene)
        {
            if (string.IsNullOrEmpty(targetScene)) return;
            if (transitionPhase == TransitionPhase.FadingOut) return;

            string currentScene = SceneManager.GetActiveScene().name;
            if (GameProgressManager.IsCampaignAdvanceTransition(currentScene, targetScene))
            {
                GameProgressManager.RecordStageCleared(currentScene, stageElapsedTimer, stageDeathCount);
                PlayerSkill_Overload.PrepareSceneCarryOverForNextStage();
            }
            else
            {
                PlayerSkill_Overload.ClearSceneCarryOver();
            }

            if (isPaused)
            {
                isPaused = false;
                showingOptions = false;
            }

            pendingTargetScene = targetScene;
            transitionPhase = TransitionPhase.FadingOut;
            transitionProgress = 0f;
            Time.timeScale = 1f;
            PlayUiSfx(clipSlashWipe, 0.72f);
        }

        private void ExecuteImmediateSceneLoad(string targetScene)
        {
            Time.timeScale = 1f;
            Projectile.DespawnAll();
            BossShockwave.DespawnAll();
            CombatBloodVfx.DespawnAll();
            EnemyBase.InvalidateSceneNavCaches();
            SceneManager.LoadScene(string.IsNullOrEmpty(targetScene) ? TitleSceneName : targetScene);
        }

        private static void SetPlayerInputBlocked(bool blocked)
        {
            var pm = FindFirstObjectByType<PlayerMovement>();
            if (pm != null)
            {
                pm.IsInputBlocked = blocked;
                var pa = pm.GetComponent<PlayerAttack>();
                var pd = pm.GetComponent<PlayerDodge>();
                var pds = pm.GetComponent<PlayerSkill_DashSlash>();
                if (pa != null) pa.IsInputBlocked = blocked;
                if (pd != null) pd.IsInputBlocked = blocked;
                if (pds != null)
                {
                    pds.IsInputBlocked = blocked;
                    if (blocked) pds.CancelAiming();
                }
            }
        }

        private static void ReleaseCursorForUi()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            var confine = FindFirstObjectByType<PlayScreenCursorConfine>();
            if (confine != null) confine.SetReleasedByEsc(true);
        }

        private static void SyncCursorLockForGameplay()
        {
            var confine = FindFirstObjectByType<PlayScreenCursorConfine>();
            if (confine != null) confine.SetReleasedByEsc(false);
        }

        private void OnGUI()
        {
            if (!(isPaused && showingOptions) && Event.current.type != EventType.Repaint)
            {
                return;
            }
            GUI.depth = -100;
            EnsureResources();
            float sw = Screen.width;
            float sh = Screen.height;
            float s = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);
            EnsureStyles(s);

            if (isMissionIntroActive)
            {
                DrawMissionIntroOverlay(sw, sh, s);
            }

            if (deathPhase != DeathSequencePhase.None)
            {
                DrawDeathShutdownOverlay(sw, sh, s);
            }

            if (isPaused)
            {
                DrawPauseOverlay(sw, sh, s);
            }

            if (transitionPhase != TransitionPhase.None)
            {
                DrawSceneTransitionCurtain(sw, sh, s);
            }
        }

        private void DrawMissionIntroOverlay(float sw, float sh, float s)
        {
            Color prev = GUI.color;
            float t = Time.unscaledTime;
            float enterEase = 1f - Mathf.Pow(1f - Mathf.Clamp01(missionIntroTimer / 0.28f), 3f);

            // Semi-transparent noir backdrop so player can glimpse starting silhouette behind briefing
            GUI.color = new Color(0.015f, 0.02f, 0.04f, 0.68f * enterEase);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

            if (GameSettingsManager.ScanlinesEnabled && scanlineTex != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.22f * enterEase);
                GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, sh), scanlineTex, new Rect(0f, 0f, 1f, sh / 4f));
            }

            // Cinema top/bottom edge bars
            float barH = Mathf.Round(34f * s);
            GUI.color = new Color(0.01f, 0.015f, 0.03f, 0.94f * enterEase);
            GUI.DrawTexture(new Rect(0f, 0f, sw, barH), whiteTex);
            GUI.DrawTexture(new Rect(0f, sh - barH, sw, barH), whiteTex);
            GUI.color = new Color(0.18f, 0.94f, 1f, 0.55f * enterEase);
            GUI.DrawTexture(new Rect(0f, barH, sw, 1.5f), whiteTex);
            GUI.color = new Color(0.96f, 0.16f, 0.34f, 0.55f * enterEase);
            GUI.DrawTexture(new Rect(0f, sh - barH - 1.5f, sw, 1.5f), whiteTex);

            // Center tactical Mission Briefing plate with neon glow & hazard accent strips
            float cardW = Mathf.Min(sw - 64f * s, Mathf.Round(740f * s));
            float cardH = Mathf.Round(256f * s);
            float slideY = (1f - enterEase) * 20f * s;
            Rect cardRect = new Rect(Mathf.Round((sw - cardW) * 0.5f), Mathf.Round((sh - cardH) * 0.5f + slideY), cardW, cardH);

            CrowHudFontsAndArt.DrawSoftGlow(cardRect, new Color(0.96f, 0.16f, 0.38f, 0.20f * enterEase), 10f * s);
            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                cardRect,
                Mathf.Round(12f * s),
                new Color(0.025f, 0.032f, 0.06f, 0.94f * enterEase),
                new Color(0.18f, 0.94f, 1f, 0.65f * enterEase),
                new Color(0.96f, 0.16f, 0.34f, 0.96f * enterEase),
                flushTopEdge: false);

            GUI.color = new Color(0.96f, 0.18f, 0.38f, 0.22f * enterEase);
            GUI.DrawTextureWithTexCoords(
                new Rect(cardRect.x + 14f * s, cardRect.y + 18f * s, 10f * s, cardRect.height - 36f * s),
                CrowHudFontsAndArt.HazardStripeTex,
                new Rect(0f, -t * 1.1f, 1f, Mathf.Max(1f, cardRect.height / 16f)));
            GUI.color = new Color(0.18f, 0.94f, 1f, 0.22f * enterEase);
            GUI.DrawTextureWithTexCoords(
                new Rect(cardRect.xMax - 24f * s, cardRect.y + 18f * s, 10f * s, cardRect.height - 36f * s),
                CrowHudFontsAndArt.HazardStripeTex,
                new Rect(0f, t * 1.1f, 1f, Mathf.Max(1f, cardRect.height / 16f)));
            CrowHudFontsAndArt.DrawAnimatedSweep(new Rect(cardRect.x + 14f * s, cardRect.y + 2f, cardRect.width - 28f * s, cardRect.height - 4f),
                new Color(0.24f, 0.94f, 1f, 0.14f * enterEase), 0.72f, 0.15f);
            GUI.color = prev;

            // Micro header tag: MISSION BRIEFING // STAGE TAG
            int prevOsdSize = osdStyle.fontSize;
            TextAnchor prevOsdAlign = osdStyle.alignment;
            osdStyle.fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s));
            osdStyle.alignment = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.24f, 0.96f, 1f, 0.92f * enterEase);
            GUI.Label(new Rect(cardRect.x + 24f * s, cardRect.y + 18f * s, cardRect.width - 48f * s, 26f * s),
                $"MISSION BRIEFING  //  {missionCodeTag}", osdStyle);

            // Stage title with subtle Katana ZERO cyan/crimson edge
            Rect titleRect = new Rect(cardRect.x + 24f * s, cardRect.y + 48f * s, cardRect.width - 48f * s, 46f * s);
            briefingTitleStyle.normal.textColor = new Color(0.18f, 0.92f, 1f, 0.42f * enterEase);
            GUI.Label(new Rect(titleRect.x - 2f * s, titleRect.y, titleRect.width, titleRect.height), missionStageTitle, briefingTitleStyle);
            briefingTitleStyle.normal.textColor = new Color(1.0f, 0.16f, 0.34f, 0.42f * enterEase);
            GUI.Label(new Rect(titleRect.x + 2f * s, titleRect.y, titleRect.width, titleRect.height), missionStageTitle, briefingTitleStyle);
            briefingTitleStyle.normal.textColor = new Color(0.98f, 0.99f, 1f, enterEase);
            GUI.Label(titleRect, missionStageTitle, briefingTitleStyle);

            // Accent divider
            float divW = cardRect.width - 96f * s;
            float divX = cardRect.x + 48f * s;
            float divY = cardRect.y + 104f * s;
            GUI.color = new Color(0.96f, 0.16f, 0.34f, 0.65f * enterEase);
            GUI.DrawTexture(new Rect(divX, divY, divW * 0.35f, 2f), whiteTex);
            GUI.color = new Color(0.18f, 0.94f, 1f, 0.55f * enterEase);
            GUI.DrawTexture(new Rect(divX + divW * 0.35f, divY, divW * 0.65f, 2f), whiteTex);

            // Target objective label & main text
            GUI.color = new Color(1.0f, 0.28f, 0.38f, 0.95f * enterEase);
            GUI.Label(new Rect(cardRect.x + 24f * s, cardRect.y + 116f * s, cardRect.width - 48f * s, 24f * s),
                "▶  TARGET OBJECTIVE", osdStyle);

            Rect objRect = new Rect(cardRect.x + 28f * s, cardRect.y + 144f * s, cardRect.width - 56f * s, 48f * s);
            CrowHudFontsAndArt.DrawShadowedText(objRect, missionObjectiveText, briefingObjectiveStyle, new Color(0.96f, 0.98f, 1f, enterEase));

            // Bottom pulsing click-to-start callout
            float pulse = 0.64f + 0.36f * Mathf.Sin(t * 6.5f);
            osdStyle.fontSize = Mathf.Max(13, Mathf.RoundToInt(16f * s));
            GUI.color = new Color(0.95f, 0.88f, 0.42f, pulse * enterEase);
            GUI.Label(new Rect(cardRect.x + 24f * s, cardRect.yMax - 46f * s, cardRect.width - 48f * s, 30f * s),
                "▸  [ 클릭 ]  임무 시작  ◂", osdStyle);

            osdStyle.alignment = prevOsdAlign;
            osdStyle.fontSize = prevOsdSize;
            GUI.color = prev;
        }

        private void DrawPauseOverlay(float sw, float sh, float s)
        {
            Color prev = GUI.color;
            float t = Time.unscaledTime;
            float openEase = 1f - Mathf.Pow(1f - Mathf.Clamp01(pauseOpenAnim), 3f);

            // Backdrop dark noir vignette + VHS scanlines
            GUI.color = new Color(0.02f, 0.03f, 0.06f, 0.80f * openEase);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

            if (GameSettingsManager.ScanlinesEnabled && scanlineTex != null)
            {
                GUI.color = new Color(1f, 1f, 1f, 0.25f * openEase);
                GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, sh), scanlineTex, new Rect(0f, 0f, 1f, sh / 4f));
            }

            // Moving subtle VHS tracking shimmer bar
            float bandY = (t * 84f) % (sh + 90f) - 45f;
            GUI.color = new Color(0.18f, 0.94f, 1f, 0.06f * openEase);
            GUI.DrawTexture(new Rect(0f, bandY, sw, 26f * s), whiteTex);
            GUI.color = new Color(0.96f, 0.16f, 0.46f, 0.04f * openEase);
            GUI.DrawTexture(new Rect(0f, bandY + 5f * s, sw, 5f * s), whiteTex);

            // Top VHS Camcorder OSD bar
            GUI.color = new Color(0.92f, 0.96f, 1f, 0.90f * openEase);
            GUI.Label(new Rect(48f * s, 32f * s, 360f * s, 34f * s), "❚❚  PAUSED  //  SYSTEM HALT", osdStyle);

            int mins = Mathf.FloorToInt(stageElapsedTimer / 60f);
            float secs = stageElapsedTimer % 60f;
            osdStyle.alignment = TextAnchor.MiddleRight;
            GUI.Label(new Rect(sw - 420f * s, 32f * s, 372f * s, 34f * s),
                $"SP  {mins:00}:{Mathf.FloorToInt(secs):00}   |   {SceneManager.GetActiveScene().name.ToUpperInvariant()}", osdStyle);
            osdStyle.alignment = TextAnchor.MiddleLeft;
            GUI.color = prev;

            if (showingOptions)
            {
                float pw = Mathf.Min(sw - 36f * s, 680f * s);
                float ph = Mathf.Min(460f * s, sh - 88f * s);
                Rect optRect = new Rect((sw - pw) * 0.5f, (sh - ph) * 0.5f, pw, ph);
                bool closeRequested = GameSettingsManager.DrawOptionsPanel(
                    optRect, s,
                    () => PlayUiSfx(clipTick, 0.45f),
                    () => PlayUiSfx(clipConfirm, 0.72f));
                if (closeRequested)
                {
                    showingOptions = false;
                }
                return;
            }

            // Center Pause Card with cyber-noir bevel plate, glow & animated sweep
            float cardW = Mathf.Min(sw - 48f * s, 620f * s);
            float cardH = Mathf.Min(428f * s, sh - 104f * s);
            float slideOffset = (1f - openEase) * 28f * s;
            Rect cardRect = new Rect((sw - cardW) * 0.5f, (sh - cardH) * 0.5f + slideOffset, cardW, cardH);

            CrowHudFontsAndArt.DrawSoftGlow(cardRect, new Color(0.18f, 0.92f, 1.0f, 0.18f * openEase), 10f * s);
            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                cardRect,
                Mathf.Round(12f * s),
                new Color(0.028f, 0.038f, 0.075f, 0.94f * openEase),
                new Color(0.24f, 0.42f, 0.64f, 0.90f * openEase),
                new Color(0.18f, 0.96f, 1.00f, 0.96f * openEase),
                flushTopEdge: false);

            // Chromatic title accent + animated sweep line
            Rect titleRect = new Rect(cardRect.x + 28f * s, cardRect.y + 20f * s, cardRect.width - 56f * s, 42f * s);
            pauseTitleStyle.normal.textColor = new Color(0.16f, 0.92f, 1f, 0.42f * openEase);
            GUI.Label(new Rect(titleRect.x - 1.5f * s, titleRect.y, titleRect.width, titleRect.height), "PAUSE MENU  //  작전 중지", pauseTitleStyle);
            pauseTitleStyle.normal.textColor = new Color(0.96f, 0.16f, 0.46f, 0.42f * openEase);
            GUI.Label(new Rect(titleRect.x + 1.5f * s, titleRect.y, titleRect.width, titleRect.height), "PAUSE MENU  //  작전 중지", pauseTitleStyle);
            pauseTitleStyle.normal.textColor = new Color(0.96f, 0.99f, 1f, openEase);
            GUI.Label(titleRect, "PAUSE MENU  //  작전 중지", pauseTitleStyle);

            Rect divRect = new Rect(cardRect.x + 28f * s, cardRect.y + 68f * s, cardRect.width - 56f * s, 2f);
            GUI.color = new Color(0.18f, 0.96f, 1.0f, 0.35f * openEase);
            GUI.DrawTexture(divRect, whiteTex);
            CrowHudFontsAndArt.DrawAnimatedSweep(divRect, new Color(0.65f, 0.98f, 1f, 0.75f * openEase), 0.7f, 0.18f);
            GUI.color = prev;

            float rowY = cardRect.y + 88f * s;
            float rowH = 54f * s;
            float gap = 10f * s;

            for (int i = 0; i < PauseMenuLabels.Length; i++)
            {
                Rect r = new Rect(cardRect.x + 28f * s, rowY + i * (rowH + gap), cardRect.width - 56f * s, rowH);
                pauseItemRects[i] = r;
                bool active = selectedPauseIndex == i;

                if (active)
                {
                    CrowHudFontsAndArt.DrawSoftGlow(r, new Color(0.95f, 0.18f, 0.50f, 0.24f * openEase), 4f * s);
                    GUI.color = new Color(0.32f, 0.06f, 0.18f, 0.72f * openEase);
                    GUI.DrawTexture(r, whiteTex);
                    GUI.color = new Color(0.98f, 0.26f, 0.56f, 0.26f * openEase);
                    GUI.DrawTextureWithTexCoords(
                        new Rect(r.x + 2f, r.y + 2f, 12f * s, r.height - 4f),
                        CrowHudFontsAndArt.HazardStripeTex,
                        new Rect(0f, -t * 1.4f, 1f, 3f));
                    CrowHudFontsAndArt.DrawAnimatedSweep(r, new Color(0.24f, 0.96f, 1f, 0.18f * openEase), 0.95f, 0.20f);
                    GUI.color = new Color(0.18f, 0.96f, 1.0f, 0.96f * openEase);
                    GUI.DrawTexture(new Rect(r.x, r.yMax - 2.5f, r.width, 2.5f), whiteTex);
                    GUI.color = new Color(0.96f, 0.22f, 0.52f, 0.92f * openEase);
                    GUI.DrawTexture(new Rect(r.x, r.y, 3f, r.height), whiteTex);
                    GUI.color = prev;
                }
                else
                {
                    GUI.color = new Color(0.055f, 0.078f, 0.132f, 0.78f * openEase);
                    GUI.DrawTexture(r, whiteTex);
                    GUI.color = new Color(0.22f, 0.36f, 0.54f, 0.50f * openEase);
                    GUI.DrawTexture(new Rect(r.x, r.y, r.width, 1f), whiteTex);
                    GUI.DrawTexture(new Rect(r.x, r.yMax - 1f, r.width, 1f), whiteTex);
                    GUI.DrawTexture(new Rect(r.x, r.y, 1f, r.height), whiteTex);
                    GUI.DrawTexture(new Rect(r.xMax - 1f, r.y, 1f, r.height), whiteTex);
                    GUI.color = prev;
                }

                string txt = active ? $"▶  {PauseMenuLabels[i]}" : $"    {PauseMenuLabels[i]}";
                GUI.Label(new Rect(r.x + 18f * s, r.y, r.width - 24f * s, r.height), txt, active ? pauseItemHoverStyle : pauseItemStyle);
            }

            // Bottom subtle keybind footer (single line, clean breathing room)
            int prevOsdSize = osdStyle.fontSize;
            osdStyle.fontSize = Mathf.RoundToInt(14f * s);
            osdStyle.alignment = TextAnchor.MiddleCenter;
            GUI.color = new Color(0.68f, 0.76f, 0.84f, 0.85f * openEase);
            GUI.Label(new Rect(cardRect.x, cardRect.yMax - 42f * s, cardRect.width, 28f * s),
                "[ ↑↓ / 마우스 ] 선택   |   [ ENTER / SPACE / 클릭 ] 실행   |   [ ESC ] 돌아가기", osdStyle);
            osdStyle.alignment = TextAnchor.MiddleLeft;
            osdStyle.fontSize = prevOsdSize;
            GUI.color = prev;
        }

        private void DrawDeathShutdownOverlay(float sw, float sh, float s)
        {
            Color prev = GUI.color;
            float t = Time.unscaledTime;

            if (deathPhase == DeathSequencePhase.ShuttingDown)
            {
                // Phase 1: 기체 손상 경보 및 상하 셔터 암전 수축
                float u = Mathf.Clamp01(deathTimer / 0.58f);
                float dimAlpha = Mathf.SmoothStep(0.35f, 0.98f, u);
                float headerFade = Mathf.Clamp01(u / 0.26f);

                // 붉은 에러 틴트에서 완전 검은 암전으로 수축
                GUI.color = new Color(Mathf.Lerp(0.16f, 0.01f, u), 0.01f, 0.02f, dimAlpha);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

                if (GameSettingsManager.ScanlinesEnabled && scanlineTex != null)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.34f * (1f - u * 0.5f));
                    GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, sh), scanlineTex, new Rect(0f, 0f, 1f, sh / 4f));
                }

                // 상하 셔터가 중앙으로 닫히며 시각 센서 셧다운 표현
                float slitHalfH = Mathf.Lerp(sh * 0.5f, 2f * s, u * u);
                GUI.color = new Color(0.01f, 0.01f, 0.02f, 0.99f);
                GUI.DrawTexture(new Rect(0f, 0f, sw, Mathf.Max(0f, sh * 0.5f - slitHalfH)), whiteTex);
                GUI.DrawTexture(new Rect(0f, sh * 0.5f + slitHalfH, sw, Mathf.Max(0f, sh * 0.5f - slitHalfH)), whiteTex);

                // 중앙 미세 붉은 전력 차단 선
                if (u > 0.45f)
                {
                    float lineAlpha = Mathf.Sin(Mathf.Clamp01((u - 0.45f) / 0.55f) * Mathf.PI);
                    GUI.color = new Color(1f, 0.20f, 0.28f, lineAlpha * 0.85f);
                    GUI.DrawTexture(new Rect(0f, sh * 0.5f - 1.5f * s, sw, 3f * s), whiteTex);
                }

                // 좌상단 기계 진단 OSD (PWR 00%)
                if (headerFade > 0.02f)
                {
                    int pwr = Mathf.RoundToInt(Mathf.Lerp(18f, 0f, Mathf.Clamp01(u / 0.7f)));
                    GUI.color = new Color(1f, 0.36f, 0.42f, 0.94f * headerFade);
                    GUI.Label(new Rect(48f * s, 32f * s, 640f * s, 34f * s), $"OPTICAL LINK // CRITICAL FAILURE   [ PWR : {pwr:00}% ]", osdStyle);

                    float cy = sh * 0.45f;
                    GUI.color = new Color(0.02f, 0.01f, 0.02f, 0.78f * headerFade);
                    GUI.DrawTexture(new Rect(0f, cy - 52f * s, sw, 114f * s), whiteTex);
                    GUI.color = new Color(1f, 0.18f, 0.28f, 0.80f * headerFade);
                    GUI.DrawTexture(new Rect(0f, cy - 52f * s, sw, 2f * s), whiteTex);
                    GUI.DrawTexture(new Rect(0f, cy + 60f * s, sw, 2f * s), whiteTex);
                    GUI.color = prev;

                    float jitter = Mathf.Sin(t * 52f) > 0.85f ? UnityEngine.Random.Range(-2.5f, 2.5f) * s : 0f;
                    Rect headerRect = new Rect(jitter, cy - 36f * s, sw, 52f * s);
                    shutdownHeaderStyle.normal.textColor = new Color(1f, 0.18f, 0.28f, 0.85f * headerFade);
                    GUI.Label(new Rect(headerRect.x + 2f * s, headerRect.y, headerRect.width, headerRect.height), "SYSTEM OFFLINE", shutdownHeaderStyle);
                    shutdownHeaderStyle.normal.textColor = new Color(0.98f, 0.98f, 1f, 0.98f * headerFade);
                    GUI.Label(headerRect, "SYSTEM OFFLINE", shutdownHeaderStyle);

                    shutdownSubStyle.normal.textColor = new Color(0.95f, 0.72f, 0.76f, 0.94f * headerFade);
                    GUI.Label(new Rect(0f, cy + 18f * s, sw, 32f * s), "CORE SHUTDOWN  //  STANDBY...", shutdownSubStyle);
                }
            }
            else if (deathPhase == DeathSequencePhase.BlackHold)
            {
                // Phase 2: 완전 암전 대기 상태 (클릭/입력 시 시안 바이저 재기동)
                GUI.color = new Color(0.01f, 0.01f, 0.02f, 1f);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

                if (GameSettingsManager.ScanlinesEnabled && scanlineTex != null)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.16f);
                    GUI.DrawTextureWithTexCoords(new Rect(0f, 0f, sw, sh), scanlineTex, new Rect(0f, 0f, 1f, sh / 4f));
                }

                float cy = sh * 0.45f;
                float enterA = Mathf.Clamp01(deathTimer / 0.22f);
                float pulse = 0.68f + 0.32f * Mathf.Sin(t * 4.2f);

                GUI.color = new Color(1f, 0.34f, 0.40f, 0.90f);
                GUI.Label(new Rect(48f * s, 32f * s, 640f * s, 34f * s), "OPTICAL LINK // OFFLINE   [ PWR : 00% ]", osdStyle);

                // 대기용 미세 시안/크림슨 라인
                GUI.color = new Color(0.18f, 0.96f, 1f, 0.38f * pulse);
                GUI.DrawTexture(new Rect(sw * 0.28f, cy - 52f * s, sw * 0.44f, 1.5f * s), whiteTex);
                GUI.DrawTexture(new Rect(sw * 0.28f, cy + 64f * s, sw * 0.44f, 1.5f * s), whiteTex);
                GUI.color = prev;

                Rect headerRect = new Rect(0f, cy - 38f * s, sw, 52f * s);
                shutdownHeaderStyle.normal.textColor = new Color(1f, 0.18f, 0.28f, 0.72f);
                GUI.Label(new Rect(headerRect.x + 2f * s, headerRect.y, headerRect.width, headerRect.height), "SYSTEM OFFLINE", shutdownHeaderStyle);
                shutdownHeaderStyle.normal.textColor = new Color(0.98f, 0.98f, 1f, 0.98f);
                GUI.Label(headerRect, "SYSTEM OFFLINE", shutdownHeaderStyle);

                shutdownSubStyle.normal.textColor = new Color(0.26f, 0.96f, 1f, pulse * enterA);
                GUI.Label(new Rect(0f, cy + 20f * s, sw, 34f * s), "[ 좌클릭 / SPACE / R ]   체크포인트 재기동 (RETRY)", shutdownSubStyle);

                int prevOsdSize = osdStyle.fontSize;
                osdStyle.fontSize = Mathf.RoundToInt(14f * s);
                osdStyle.alignment = TextAnchor.MiddleCenter;
                GUI.color = new Color(0.55f, 0.62f, 0.70f, 0.85f * enterA);
                GUI.Label(new Rect(0f, sh - 68f * s, sw, 28f * s), "[ ESC ]  타이틀 화면으로 돌아가기", osdStyle);
                osdStyle.alignment = TextAnchor.MiddleLeft;
                osdStyle.fontSize = prevOsdSize;
            }
            else if (deathPhase == DeathSequencePhase.Rebooting)
            {
                // Phase 3: 시안(Cyan) 광학 바이저 셔터가 위아래로 열리며 복구된 구역으로 재기동
                float u = Mathf.Clamp01(deathTimer / 0.42f);
                float openEase = 1f - Mathf.Pow(1f - u, 3f);
                float slitHalfH = Mathf.Lerp(2f * s, sh * 0.55f, openEase);

                // 상하로 열리는 블랙 셔터
                GUI.color = new Color(0.01f, 0.01f, 0.02f, Mathf.Lerp(1f, 0f, u * u));
                GUI.DrawTexture(new Rect(0f, 0f, sw, Mathf.Max(0f, sh * 0.5f - slitHalfH)), whiteTex);
                GUI.DrawTexture(new Rect(0f, sh * 0.5f + slitHalfH, sw, Mathf.Max(0f, sh * 0.5f - slitHalfH)), whiteTex);

                // 셔터 경계선을 따라 번지는 시안 바이저 스캔 빔
                float beamAlpha = (1f - u) * 0.88f;
                GUI.color = new Color(0.20f, 0.96f, 1f, beamAlpha);
                float topEdgeY = Mathf.Max(0f, sh * 0.5f - slitHalfH);
                float botEdgeY = Mathf.Min(sh, sh * 0.5f + slitHalfH);
                GUI.DrawTexture(new Rect(0f, topEdgeY, sw, 2.5f * s), whiteTex);
                GUI.DrawTexture(new Rect(0f, botEdgeY - 2.5f * s, sw, 2.5f * s), whiteTex);

                // 전체 화면 시안 광학 플래시 잔광 & 스캔라인
                GUI.color = new Color(0.12f, 0.85f, 1f, (1f - u) * 0.16f);
                GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

                // 좌상단 재기동 완료 표시
                int pwr = Mathf.RoundToInt(Mathf.Lerp(40f, 100f, openEase));
                GUI.color = new Color(0.26f, 0.98f, 1f, (1f - u * 0.85f));
                GUI.Label(new Rect(48f * s, 32f * s, 460f * s, 34f * s), $"OPTICAL VISOR // ONLINE   [ PWR : {pwr:00}% ]", osdStyle);
            }

            GUI.color = prev;
        }

        private void DrawSceneTransitionCurtain(float sw, float sh, float s)
        {
            Color prev = GUI.color;
            float coverAlpha = transitionPhase == TransitionPhase.FadingOut
                ? Mathf.SmoothStep(0f, 1f, transitionProgress)
                : Mathf.SmoothStep(1f, 0f, transitionProgress);

            GUI.color = new Color(0.02f, 0.02f, 0.04f, coverAlpha);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), whiteTex);

            // Neon cyan horizontal slash flash during sweep
            float slashStrength = Mathf.Sin(transitionProgress * Mathf.PI);
            if (slashStrength > 0.05f)
            {
                float sliceY = sh * 0.50f;
                float sliceH = (3f + slashStrength * 5f) * s;
                GUI.color = new Color(0.24f, 0.96f, 1f, slashStrength * 0.88f);
                GUI.DrawTexture(new Rect(0f, sliceY - sliceH * 0.5f, sw, sliceH), whiteTex);
            }
            GUI.color = prev;
        }

        private static Vector2 GetGuiMousePos()
        {
            if (Mouse.current == null) return new Vector2(-1f, -1f);
            Vector2 p = Mouse.current.position.ReadValue();
            return new Vector2(p.x, Screen.height - p.y);
        }

        private static bool WasLeftMousePressed()
        {
            return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        }

        private static bool WasConfirmKeyPressed()
        {
            if (Keyboard.current == null) return false;
            return Keyboard.current.spaceKey.wasPressedThisFrame ||
                   Keyboard.current.enterKey.wasPressedThisFrame ||
                   Keyboard.current.numpadEnterKey.wasPressedThisFrame;
        }

        private void EnsureResources()
        {
            if (whiteTex == null)
            {
                whiteTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                whiteTex.SetPixel(0, 0, Color.white);
                whiteTex.Apply();
                whiteTex.hideFlags = HideFlags.HideAndDontSave;
            }
            if (scanlineTex == null)
            {
                scanlineTex = new Texture2D(1, 4, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Repeat,
                    hideFlags = HideFlags.HideAndDontSave
                };
                scanlineTex.SetPixels(new[]
                {
                    new Color(0f, 0f, 0f, 0.58f),
                    new Color(0f, 0f, 0f, 0.20f),
                    new Color(0f, 0f, 0f, 0f),
                    new Color(0f, 0f, 0f, 0f)
                });
                scanlineTex.Apply();
            }
        }

        private void EnsureAudio()
        {
            uiAudio = GetComponent<AudioSource>();
            if (uiAudio == null) uiAudio = gameObject.AddComponent<AudioSource>();
            uiAudio.playOnAwake = false;
            uiAudio.spatialBlend = 0f;
            uiAudio.outputAudioMixerGroup = CROW.Audio.SfxManager.GetMixerGroup("SFX_UI");

            clipTick = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiClick) ?? BuildTone("LoopTick", 880f, 1120f, 0.032f, 0.16f, 0.08f);
            clipConfirm = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiClick) ?? BuildTone("LoopConfirm", 540f, 900f, 0.075f, 0.25f, 0.12f);
            clipPause = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.UiClick) ?? BuildTone("LoopPause", 360f, 520f, 0.09f, 0.26f, 0.15f);
            clipPowerDown = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.CorePowerDown) ?? BuildTone("CorePowerDown", 640f, 58f, 0.45f, 0.36f, 0.32f);
            clipRebootChime = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.VisorReboot) ?? BuildTone("VisorReboot", 320f, 1080f, 0.22f, 0.30f, 0.14f);
            clipSlashWipe = CROW.Audio.SfxManager.GetClip(CROW.Audio.SfxId.KatanaSlash1) ?? BuildTone("LoopSlashWipe", 1250f, 320f, 0.20f, 0.32f, 0.50f);
        }

        private void PlayUiSfx(AudioClip clip, float baseVol)
        {
            if (uiAudio != null && clip != null)
            {
                uiAudio.PlayOneShot(clip, baseVol * GameSettingsManager.EffectiveSfxGain);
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

        private void EnsureStyles(float s)
        {
            int key = Mathf.RoundToInt(s * 100f);
            if (osdStyle != null && cachedStyleScale == key) return;
            cachedStyleScale = key;

            osdStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetMonoFont(Mathf.RoundToInt(16f * s)),
                fontSize = Mathf.RoundToInt(16f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            osdStyle.normal.textColor = Color.white;

            pauseTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(24f * s)),
                fontSize = Mathf.RoundToInt(24f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            pauseTitleStyle.normal.textColor = new Color(0.24f, 0.96f, 1f, 1f);

            pauseItemStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(19f * s)),
                fontSize = Mathf.RoundToInt(19f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleLeft
            };
            pauseItemStyle.normal.textColor = new Color(0.76f, 0.82f, 0.90f, 0.95f);

            pauseItemHoverStyle = new GUIStyle(pauseItemStyle)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(20f * s)),
                fontSize = Mathf.RoundToInt(20f * s)
            };
            pauseItemHoverStyle.normal.textColor = new Color(0.32f, 0.98f, 1f, 1f);

            shutdownHeaderStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.RoundToInt(36f * s)),
                fontSize = Mathf.RoundToInt(36f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            shutdownSubStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetMonoFont(Mathf.RoundToInt(15f * s)),
                fontSize = Mathf.RoundToInt(15f * s),
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter
            };

            briefingTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.Max(22, Mathf.RoundToInt(30f * s))),
                fontSize = Mathf.Max(22, Mathf.RoundToInt(30f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            briefingObjectiveStyle = new GUIStyle(GUI.skin.label)
            {
                font = CrowHudFontsAndArt.GetDisplayFont(Mathf.Max(16, Mathf.RoundToInt(21f * s))),
                fontSize = Mathf.Max(16, Mathf.RoundToInt(21f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter,
                wordWrap = true
            };
        }
    }
}
