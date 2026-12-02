using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;
using CROW.Enemy;
using CROW.Player;
using CROW.UI;

namespace CROW.Environment
{
    /// <summary>
    /// 프롤로그 튜토리얼 씬(00_Tutorial_Gate) 전용 연출 및 진행 컨트롤러:
    /// 1) 슬럼 외곽 보행 + 상부(HQ // CONTROL) 무전 명령 하달
    /// 2) 검문소 앞 단검·진압봉·권총 적 3인 대치 및 대화
    /// 3) 권총적 사격 -> 코앞 탄환 타임스톱 -> [LMB] 좌클릭 유도 -> 카타나 반사(Deflect) 즉사
    /// 4) 잔여 2인(단검·진압봉) 실전 전투 + 미니 조작 힌트 -> 슬럼 입구 개방 -> 01_Slum_Early 진입
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TutorialGateController : MonoBehaviour
    {
        public enum TutorialPhase
        {
            IntroWalkAndRadio = 0,
            CheckpointDialogue = 1,
            PistolWindupAndShot = 2,
            BulletFreezeAwaitClick = 3,
            BulletReturning = 4,
            CombatKnifeAndBaton = 5,
            ExitUnlocked = 6,
            TransitioningOut = 7
        }

        private struct DialogueEntry
        {
            public string SpeakerTag;
            public Color AccentColor;
            public int PortraitKind; // 0: HQ, 1: Cartel, 2: CROW
            public string Text;
        }

        public static TutorialGateController Instance { get; private set; }
        public static bool IsInCinematicCutscene =>
            Instance != null &&
            (Instance.phase == TutorialPhase.IntroWalkAndRadio ||
             Instance.phase == TutorialPhase.CheckpointDialogue ||
             Instance.phase == TutorialPhase.PistolWindupAndShot ||
             Instance.phase == TutorialPhase.BulletFreezeAwaitClick);

        [Header("Scene Actor References")]
        [SerializeField] private PlayerMovement playerMovement;
        [SerializeField] private PlayerAttack playerAttack;
        [SerializeField] private PlayerDodge playerDodge;
        [SerializeField] private PlayerSkill_DashSlash dashSkill;
        [SerializeField] private PlayerSkill_Overload overloadSkill;
        [SerializeField] private DummyMeleeEnemy knifeEnemy;
        [SerializeField] private DummyBatonEnemy batonEnemy;
        [SerializeField] private DummyShooterEnemy pistolEnemy;

        [Header("Navigation & Exit Gate")]
        [SerializeField] private float walkStopX = 14.0f;
        [SerializeField] private float exitTriggerX = 29.8f;
        [SerializeField] private string nextStageSceneName = "01_Slum_Early";
        [SerializeField] private Transform exitBarrierPanel;
        [SerializeField] private SpriteRenderer exitBarrierNeonStrip;

        [Header("Parry Freeze Tuning")]
        [SerializeField] private float tutorialBulletSpeed = 11.0f;
        [SerializeField] private float freezeDistanceX = 1.55f;

        private static readonly DialogueEntry[] RadioLines =
        {
            new DialogueEntry
            {
                SpeakerTag = "HQ // CONTROL",
                AccentColor = new Color(0.16f, 0.92f, 1.00f, 1f),
                PortraitKind = 0,
                Text = "수신 감도 양호. 크로우, 슬럼 외곽 작전 구역 접근을 확인했다."
            },
            new DialogueEntry
            {
                SpeakerTag = "HQ // CONTROL",
                AccentColor = new Color(0.16f, 0.92f, 1.00f, 1f),
                PortraitKind = 0,
                Text = "이번 표적은 국가의 눈을 피해 군용 병기를 비밀리에 양산 중인 카르텔의 수장이다."
            },
            new DialogueEntry
            {
                SpeakerTag = "HQ // CONTROL",
                AccentColor = new Color(0.16f, 0.92f, 1.00f, 1f),
                PortraitKind = 0,
                Text = "전방 검문소를 즉시 제압하고 슬럼 내부로 진입하라. 이상."
            }
        };

        private static readonly DialogueEntry[] CheckpointLines =
        {
            new DialogueEntry
            {
                SpeakerTag = "카르텔 검문병",
                AccentColor = new Color(1.00f, 0.56f, 0.20f, 1f),
                PortraitKind = 1,
                Text = "거기 멈춰. 통행 허가 없는 놈은 슬럼 안으로 한 발짝도 못 들인다."
            },
            new DialogueEntry
            {
                SpeakerTag = "카르텔 검문병",
                AccentColor = new Color(1.00f, 0.56f, 0.20f, 1f),
                PortraitKind = 1,
                Text = "…잠깐. 검은 슈트에 푸른 바이저… 설마 상부에서 쫓는 개조 킬러인가?!"
            },
            new DialogueEntry
            {
                SpeakerTag = "CROW",
                AccentColor = new Color(0.22f, 0.96f, 1.00f, 1f),
                PortraitKind = 2,
                Text = "……길을 비켜. 아니면 전원 여기서 끝낸다."
            },
            new DialogueEntry
            {
                SpeakerTag = "카르텔 검문병",
                AccentColor = new Color(1.00f, 0.26f, 0.34f, 1f),
                PortraitKind = 1,
                Text = "제길, 말로 안 통하는 놈이다! 당장 쏴!!"
            }
        };

        private TutorialPhase phase = TutorialPhase.IntroWalkAndRadio;
        private int dialogueIndex;
        private float visibleCharFloat;
        private int lastTypedChars;
        private float lineHoldTimer;
        private float phaseTimer;
        private float letterboxRatio = 1f;
        private float combatHintsAlpha;

        private Projectile trackedBullet;
        private Vector3 barrierClosedLocalPos;
        private bool barrierOpened;

        private AudioSource sfxAudio;
        private AudioClip clipRadioBlip;
        private AudioClip clipGuardBlip;
        private AudioClip clipCrowBlip;
        private AudioClip clipFreezeBass;
        private AudioClip clipParryClang;
        private AudioClip clipGateUnlock;

        private GUIStyle speakerStyle;
        private GUIStyle dialogueBodyStyle;
        private GUIStyle subPromptStyle;
        private GUIStyle parryTitleStyle;
        private GUIStyle parrySubStyle;
        private GUIStyle hintKeyStyle;
        private GUIStyle hintDescStyle;
        private int cachedScaleKey = -1;

        private void Awake()
        {
            Instance = this;
            BindMissingReferences();
            InitProceduralSfx();
            if (exitBarrierPanel != null)
            {
                barrierClosedLocalPos = exitBarrierPanel.localPosition;
            }
        }

        private void OnEnable()
        {
            SandboxResetController.OnAfterSandboxReset += HandleAfterSandboxReset;
        }

        private void OnDisable()
        {
            SandboxResetController.OnAfterSandboxReset -= HandleAfterSandboxReset;
            if (phase == TutorialPhase.BulletFreezeAwaitClick && Time.timeScale < 0.5f)
            {
                Time.timeScale = 1f;
            }
        }

        private void Start()
        {
            BeginIntroWalkPhase();
        }

        private void BindMissingReferences()
        {
            if (playerMovement == null) playerMovement = FindFirstObjectByType<PlayerMovement>();
            if (playerMovement != null)
            {
                if (playerAttack == null) playerAttack = playerMovement.GetComponent<PlayerAttack>();
                if (playerDodge == null) playerDodge = playerMovement.GetComponent<PlayerDodge>();
                if (dashSkill == null) dashSkill = playerMovement.GetComponent<PlayerSkill_DashSlash>();
                if (overloadSkill == null) overloadSkill = playerMovement.GetComponent<PlayerSkill_Overload>();
            }
            if (knifeEnemy == null) knifeEnemy = FindFirstObjectByType<DummyMeleeEnemy>();
            if (batonEnemy == null) batonEnemy = FindFirstObjectByType<DummyBatonEnemy>();
            if (pistolEnemy == null) pistolEnemy = FindFirstObjectByType<DummyShooterEnemy>();
        }

        private void BeginIntroWalkPhase()
        {
            phase = TutorialPhase.IntroWalkAndRadio;
            dialogueIndex = 0;
            visibleCharFloat = 0f;
            lastTypedChars = 0;
            lineHoldTimer = 0f;
            phaseTimer = 0f;
            letterboxRatio = 1f;
            combatHintsAlpha = 0f;
            barrierOpened = false;

            SetAllEnemyAiEnabled(false);
            FaceAllEnemiesLeft();

            if (playerMovement != null)
            {
                playerMovement.IsInputBlocked = true;
                playerMovement.SetScriptedHorizontalWalk(true, 0.52f);
            }
            SetCombatControlsEnabled(false);
        }

        private void HandleAfterSandboxReset()
        {
            // 사망 후 재시작 시, 이미 권총 패링을 지나 검·진압봉 전투 중이었다면 전투 체크포인트로 즉시 복구
            if (phase >= TutorialPhase.CombatKnifeAndBaton)
            {
                EnterCombatCheckpointOnRetry();
            }
            else
            {
                BeginIntroWalkPhase();
            }
        }

        private void EnterCombatCheckpointOnRetry()
        {
            Time.timeScale = 1f;
            trackedBullet = null;
            phase = TutorialPhase.CombatKnifeAndBaton;
            letterboxRatio = 0f;
            combatHintsAlpha = 1f;
            barrierOpened = false;

            if (exitBarrierPanel != null)
            {
                exitBarrierPanel.localPosition = barrierClosedLocalPos;
            }
            if (exitBarrierNeonStrip != null)
            {
                exitBarrierNeonStrip.color = new Color(1.0f, 0.22f, 0.30f, 0.95f);
            }

            if (playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                playerMovement.transform.position = new Vector3(walkStopX, 0.06f, 0f);
                var rb = playerMovement.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = Vector2.zero;
                playerMovement.FacingDirection = 1f;
                playerMovement.IsInputBlocked = false;
            }

            if (pistolEnemy != null && pistolEnemy.gameObject.activeSelf)
            {
                pistolEnemy.gameObject.SetActive(false);
            }

            if (knifeEnemy != null) knifeEnemy.enabled = true;
            if (batonEnemy != null) batonEnemy.enabled = true;
            SetCombatControlsEnabled(true);
        }

        private void Update()
        {
            if (KatanaGameLoopUI.IsBlockingGameplayInput) return;

            float udt = Time.unscaledDeltaTime;
            phaseTimer += udt;

            switch (phase)
            {
                case TutorialPhase.IntroWalkAndRadio:
                    UpdateIntroWalkAndRadio(udt);
                    break;
                case TutorialPhase.CheckpointDialogue:
                    UpdateCheckpointDialogue(udt);
                    break;
                case TutorialPhase.PistolWindupAndShot:
                    UpdatePistolWindupAndShot(udt);
                    break;
                case TutorialPhase.BulletFreezeAwaitClick:
                    UpdateBulletFreezeAwaitClick();
                    break;
                case TutorialPhase.BulletReturning:
                    UpdateBulletReturning(udt);
                    break;
                case TutorialPhase.CombatKnifeAndBaton:
                    UpdateCombatKnifeAndBaton(udt);
                    break;
                case TutorialPhase.ExitUnlocked:
                    UpdateExitUnlocked(udt);
                    break;
            }
        }

        private void UpdateIntroWalkAndRadio(float dt)
        {
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, 1f, dt * 4f);

            bool arrived = playerMovement == null || playerMovement.transform.position.x >= walkStopX;
            if (arrived && playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                var rb = playerMovement.GetComponent<Rigidbody2D>();
                if (rb != null) rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
            }

            DialogueEntry current = RadioLines[dialogueIndex];
            bool finishedTyping = StepTypewriter(current.Text, current.PortraitKind, dt, 34f);

            bool skipInput = WasAdvancePressed();
            if (skipInput)
            {
                if (!finishedTyping)
                {
                    visibleCharFloat = current.Text.Length;
                }
                else
                {
                    AdvanceRadioOrStartDialogue(arrived);
                    return;
                }
            }

            if (finishedTyping)
            {
                lineHoldTimer += dt;
                // 보행 길이에 맞춰 자연스럽게 1~3번 무전이 순차 전환
                if (lineHoldTimer >= 1.55f)
                {
                    AdvanceRadioOrStartDialogue(arrived);
                }
            }
        }

        private void AdvanceRadioOrStartDialogue(bool playerArrived)
        {
            if (dialogueIndex + 1 < RadioLines.Length)
            {
                dialogueIndex++;
                visibleCharFloat = 0f;
                lastTypedChars = 0;
                lineHoldTimer = 0f;
                return;
            }

            if (playerArrived)
            {
                BeginCheckpointDialogue();
            }
        }

        private void BeginCheckpointDialogue()
        {
            phase = TutorialPhase.CheckpointDialogue;
            dialogueIndex = 0;
            visibleCharFloat = 0f;
            lastTypedChars = 0;
            lineHoldTimer = 0f;
            phaseTimer = 0f;

            if (playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                playerMovement.FacingDirection = 1f;
            }
            FaceAllEnemiesLeft();
        }

        private void UpdateCheckpointDialogue(float dt)
        {
            DialogueEntry current = CheckpointLines[dialogueIndex];
            bool finishedTyping = StepTypewriter(current.Text, current.PortraitKind, dt, 38f);

            if (WasAdvancePressed())
            {
                if (!finishedTyping)
                {
                    visibleCharFloat = current.Text.Length;
                }
                else if (dialogueIndex + 1 < CheckpointLines.Length)
                {
                    dialogueIndex++;
                    visibleCharFloat = 0f;
                    lastTypedChars = 0;
                }
                else
                {
                    BeginPistolShotPhase();
                }
            }
        }

        private void BeginPistolShotPhase()
        {
            phase = TutorialPhase.PistolWindupAndShot;
            phaseTimer = 0f;
            trackedBullet = null;

            if (pistolEnemy != null)
            {
                pistolEnemy.SetScriptedPose(-1f, EnemyState.Windup);
            }
        }

        private void UpdatePistolWindupAndShot(float dt)
        {
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, 0.55f, dt * 3f);

            if (trackedBullet == null)
            {
                if (phaseTimer >= 0.34f)
                {
                    if (pistolEnemy != null)
                    {
                        trackedBullet = pistolEnemy.FireScriptedTutorialShot(tutorialBulletSpeed);
                    }

                    if (trackedBullet == null)
                    {
                        // 안전 fallback: 적 프리팹/투사체가 누락된 경우 즉시 전투 개방
                        BeginCombatKnifeAndBaton();
                    }
                }
                return;
            }

            if (!trackedBullet.gameObject.activeInHierarchy)
            {
                BeginCombatKnifeAndBaton();
                return;
            }

            float playerX = playerMovement != null ? playerMovement.transform.position.x : walkStopX;
            if (trackedBullet.transform.position.x <= playerX + freezeDistanceX)
            {
                BeginBulletFreezePhase();
            }
        }

        private void BeginBulletFreezePhase()
        {
            phase = TutorialPhase.BulletFreezeAwaitClick;
            phaseTimer = 0f;
            Time.timeScale = 0f;
            PlaySfx(clipFreezeBass, 0.85f);
        }

        private void UpdateBulletFreezeAwaitClick()
        {
            if (trackedBullet == null || !trackedBullet.gameObject.activeInHierarchy)
            {
                Time.timeScale = 1f;
                BeginCombatKnifeAndBaton();
                return;
            }

            bool clicked = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            if (!clicked) return;

            ExecuteTutorialBulletDeflect();
        }

        private void ExecuteTutorialBulletDeflect()
        {
            Time.timeScale = 1f;
            phase = TutorialPhase.BulletReturning;
            phaseTimer = 0f;

            Vector2 chestPos = playerMovement != null
                ? (Vector2)playerMovement.transform.position + Vector2.up * 0.65f
                : new Vector2(walkStopX, 0.65f);
            Vector2 bulletPos = trackedBullet != null ? (Vector2)trackedBullet.transform.position : chestPos + Vector2.right;
            Vector2 slashDir = (bulletPos - chestPos).normalized;
            if (slashDir.sqrMagnitude < 0.001f) slashDir = Vector2.right;

            if (playerAttack != null)
            {
                playerAttack.IsInputBlocked = false;
                playerAttack.ForceTutorialSlashToward(slashDir);
            }

            PlaySfx(clipParryClang, 0.95f);

            if (trackedBullet != null)
            {
                Vector2 pistolTarget = pistolEnemy != null
                    ? (Vector2)pistolEnemy.transform.position + Vector2.up * 0.72f
                    : bulletPos + Vector2.right * 8f;
                Vector2 returnDir = (pistolTarget - bulletPos).normalized;
                if (returnDir.sqrMagnitude < 0.001f) returnDir = Vector2.right;
                trackedBullet.Deflect(returnDir, ignoresGuard: true);
            }

            if (TimeController.Instance != null)
            {
                TimeController.Instance.DoHitStop(0.065f);
            }
        }

        private void UpdateBulletReturning(float dt)
        {
            letterboxRatio = Mathf.MoveTowards(letterboxRatio, 0f, dt * 4.5f);

            bool pistolDead = pistolEnemy == null || pistolEnemy.IsDead || !pistolEnemy.gameObject.activeInHierarchy;
            if (pistolDead)
            {
                if (phaseTimer >= 0.25f)
                {
                    BeginCombatKnifeAndBaton();
                }
                return;
            }

            // 안전 보장: 만약 반사탄이 미세 오차로 빗나갔더라도 0.8초 내 사수 즉사 처리
            if (phaseTimer >= 0.80f && pistolEnemy != null && !pistolEnemy.IsDead)
            {
                pistolEnemy.TakeDamage(new HitInfo
                {
                    Attacker = OwnerType.Player,
                    AttackType = AttackType.Projectile,
                    HitDirection = Vector2.right,
                    KnockbackForce = 8f,
                    HitPoint = pistolEnemy.transform.position + Vector3.up * 0.72f,
                    IgnoresGuard = true
                });
                BeginCombatKnifeAndBaton();
            }
        }

        private void BeginCombatKnifeAndBaton()
        {
            Time.timeScale = 1f;
            phase = TutorialPhase.CombatKnifeAndBaton;
            phaseTimer = 0f;
            letterboxRatio = 0f;

            if (playerMovement != null)
            {
                playerMovement.SetScriptedHorizontalWalk(false);
                playerMovement.IsInputBlocked = false;
            }
            SetCombatControlsEnabled(true);

            StartCoroutine(ActivateRemainingGuardsAfterStartle());
        }

        private IEnumerator ActivateRemainingGuardsAfterStartle()
        {
            // 동료 사수가 탄환 반사로 즉사한 직후 짧은 경직(0.45초) 후 돌진 개시
            yield return new WaitForSeconds(0.45f);
            if (phase != TutorialPhase.CombatKnifeAndBaton) yield break;
            if (knifeEnemy != null && !knifeEnemy.IsDead) knifeEnemy.enabled = true;
            if (batonEnemy != null && !batonEnemy.IsDead) batonEnemy.enabled = true;
        }

        private void UpdateCombatKnifeAndBaton(float dt)
        {
            combatHintsAlpha = Mathf.MoveTowards(combatHintsAlpha, 1f, dt * 3.5f);

            bool knifeDone = knifeEnemy == null || knifeEnemy.IsDead || !knifeEnemy.gameObject.activeInHierarchy;
            bool batonDone = batonEnemy == null || batonEnemy.IsDead || !batonEnemy.gameObject.activeInHierarchy;
            if (knifeDone && batonDone)
            {
                UnlockExitGate();
            }
        }

        private void UnlockExitGate()
        {
            phase = TutorialPhase.ExitUnlocked;
            phaseTimer = 0f;
            barrierOpened = true;
            PlaySfx(clipGateUnlock, 0.85f);

            if (exitBarrierNeonStrip != null)
            {
                exitBarrierNeonStrip.color = new Color(0.24f, 1.0f, 0.62f, 1f);
            }
        }

        private void UpdateExitUnlocked(float dt)
        {
            combatHintsAlpha = Mathf.MoveTowards(combatHintsAlpha, 0f, dt * 2.5f);

            if (barrierOpened && exitBarrierPanel != null)
            {
                Vector3 openTarget = barrierClosedLocalPos + new Vector3(0f, 3.2f, 0f);
                exitBarrierPanel.localPosition = Vector3.MoveTowards(exitBarrierPanel.localPosition, openTarget, dt * 6.5f);
            }

            if (playerMovement != null && playerMovement.transform.position.x >= exitTriggerX)
            {
                phase = TutorialPhase.TransitioningOut;
                playerMovement.IsInputBlocked = true;
                if (KatanaGameLoopUI.Instance != null)
                {
                    KatanaGameLoopUI.Instance.TransitionToScene(nextStageSceneName);
                }
                else
                {
                    UnityEngine.SceneManagement.SceneManager.LoadScene(nextStageSceneName);
                }
            }
        }

        private void SetAllEnemyAiEnabled(bool state)
        {
            if (knifeEnemy != null) knifeEnemy.enabled = state;
            if (batonEnemy != null) batonEnemy.enabled = state;
            if (pistolEnemy != null) pistolEnemy.enabled = state;
        }

        private void FaceAllEnemiesLeft()
        {
            if (knifeEnemy != null) knifeEnemy.SetScriptedPose(-1f, EnemyState.Idle);
            if (batonEnemy != null) batonEnemy.SetScriptedPose(-1f, EnemyState.Idle);
            if (pistolEnemy != null) pistolEnemy.SetScriptedPose(-1f, EnemyState.Idle);
        }

        private void SetCombatControlsEnabled(bool unlocked)
        {
            if (playerAttack != null) playerAttack.IsInputBlocked = !unlocked;
            if (playerDodge != null) playerDodge.enabled = unlocked;
            if (dashSkill != null) dashSkill.enabled = unlocked;
            if (overloadSkill != null) overloadSkill.enabled = unlocked;
        }

        private bool StepTypewriter(string fullText, int portraitKind, float dt, float charsPerSec)
        {
            int len = fullText.Length;
            visibleCharFloat = Mathf.Min(len, visibleCharFloat + dt * charsPerSec);
            int curChars = Mathf.FloorToInt(visibleCharFloat);

            if (curChars > lastTypedChars)
            {
                if (curChars % 2 == 1)
                {
                    AudioClip clip = portraitKind == 0 ? clipRadioBlip : (portraitKind == 2 ? clipCrowBlip : clipGuardBlip);
                    PlaySfx(clip, 0.36f);
                }
                lastTypedChars = curChars;
            }
            return curChars >= len;
        }

        private static bool WasAdvancePressed()
        {
            bool click = Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
            bool key = Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame);
            return click || key;
        }

        private void OnGUI()
        {
            if (KatanaGameLoopUI.IsPaused || KatanaGameLoopUI.IsDeathRewindActive || KatanaGameLoopUI.IsTransitioning)
            {
                return;
            }

            GUI.depth = -20;
            float sw = Screen.width;
            float sh = Screen.height;
            float s = Mathf.Clamp(sh / 1080f, 0.72f, 1.35f);
            EnsureStyles(s);

            DrawLetterbox(sw, sh, s);

            if (phase == TutorialPhase.IntroWalkAndRadio)
            {
                DrawRadioCodecWindow(sw, s);
            }
            else if (phase == TutorialPhase.CheckpointDialogue)
            {
                DrawCheckpointDialogueBox(sw, sh, s);
            }
            else if (phase == TutorialPhase.PistolWindupAndShot)
            {
                DrawPistolLaserWarning();
            }
            else if (phase == TutorialPhase.BulletFreezeAwaitClick)
            {
                DrawBulletFreezePrompt(sw, sh, s);
            }

            if (combatHintsAlpha > 0.02f)
            {
                DrawCombatMiniHints(sh, s);
            }

            if (phase == TutorialPhase.ExitUnlocked)
            {
                DrawExitGuideBanner(sw, sh, s);
            }
        }

        private void DrawLetterbox(float sw, float sh, float s)
        {
            if (letterboxRatio <= 0.01f) return;
            float barH = Mathf.Round(58f * s * letterboxRatio);
            Color prev = GUI.color;
            GUI.color = new Color(0.015f, 0.02f, 0.035f, 0.96f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, barH), CrowHudFontsAndArt.WhiteTex);
            GUI.DrawTexture(new Rect(0f, sh - barH, sw, barH), CrowHudFontsAndArt.WhiteTex);
            GUI.color = new Color(0.14f, 0.78f, 0.96f, 0.35f * letterboxRatio);
            GUI.DrawTexture(new Rect(0f, barH, sw, 1.5f), CrowHudFontsAndArt.WhiteTex);
            GUI.DrawTexture(new Rect(0f, sh - barH - 1.5f, sw, 1.5f), CrowHudFontsAndArt.WhiteTex);
            GUI.color = prev;
        }

        private void DrawRadioCodecWindow(float sw, float s)
        {
            DialogueEntry entry = RadioLines[dialogueIndex];
            string visible = entry.Text.Substring(0, Mathf.Clamp(Mathf.FloorToInt(visibleCharFloat), 0, entry.Text.Length));

            float boxW = Mathf.Round(760f * s);
            float boxH = Mathf.Round(132f * s);
            float boxX = Mathf.Round((sw - boxW) * 0.5f);
            float boxY = Mathf.Round(76f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(boxX, boxY, boxW, boxH),
                Mathf.Round(10f * s),
                new Color(0.03f, 0.05f, 0.09f, 0.95f),
                new Color(0.24f, 0.42f, 0.62f, 0.85f),
                entry.AccentColor,
                flushTopEdge: false);

            float pSize = Mathf.Round(104f * s);
            Rect portraitFrame = new Rect(boxX + 14f * s, boxY + 14f * s, pSize, pSize);
            DrawPortraitFrame(portraitFrame, CrowHudFontsAndArt.HqPortraitTex, entry.AccentColor, s);

            float textX = portraitFrame.xMax + 18f * s;
            float textW = boxW - (pSize + 48f * s);

            // Codec header + animated audio frequency visualizer
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX, boxY + 12f * s, 260f * s, 24f * s),
                $"◈  {entry.SpeakerTag}", speakerStyle, entry.AccentColor);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX + 260f * s, boxY + 14f * s, textW - 260f * s, 20f * s),
                "ENC-CH // 094.2 MHz", subPromptStyle, new Color(0.55f, 0.78f, 0.92f, 0.85f));

            DrawCodecWaveform(boxX + boxW - 108f * s, boxY + 16f * s, visibleCharFloat < entry.Text.Length, s);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX, boxY + 42f * s, textW, 60f * s),
                visible, dialogueBodyStyle, new Color(0.92f, 0.97f, 1.00f, 1f));

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX, boxY + boxH - 26f * s, textW, 20f * s),
                "[ 클릭 / SPACE ]  다음", subPromptStyle, new Color(0.56f, 0.80f, 0.94f, 0.85f));
        }

        private void DrawCheckpointDialogueBox(float sw, float sh, float s)
        {
            DialogueEntry entry = CheckpointLines[dialogueIndex];
            string visible = entry.Text.Substring(0, Mathf.Clamp(Mathf.FloorToInt(visibleCharFloat), 0, entry.Text.Length));

            float boxW = Mathf.Round(780f * s);
            float boxH = Mathf.Round(136f * s);
            float boxX = Mathf.Round((sw - boxW) * 0.5f);
            float boxY = Mathf.Round(sh - 58f * s - boxH - 18f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(boxX, boxY, boxW, boxH),
                Mathf.Round(10f * s),
                new Color(0.035f, 0.042f, 0.075f, 0.96f),
                new Color(0.28f, 0.36f, 0.50f, 0.85f),
                entry.AccentColor,
                flushTopEdge: false);

            Texture2D portrait = entry.PortraitKind == 2
                ? CrowHudFontsAndArt.CrowPortraitTex
                : CrowHudFontsAndArt.CartelPortraitTex;

            float pSize = Mathf.Round(108f * s);
            Rect portraitFrame = new Rect(boxX + 14f * s, boxY + 14f * s, pSize, pSize);
            DrawPortraitFrame(portraitFrame, portrait, entry.AccentColor, s);

            float textX = portraitFrame.xMax + 18f * s;
            float textW = boxW - (pSize + 48f * s);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX, boxY + 14f * s, textW, 26f * s),
                entry.SpeakerTag, speakerStyle, entry.AccentColor);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX, boxY + 46f * s, textW, 56f * s),
                visible, dialogueBodyStyle, new Color(0.95f, 0.97f, 1.00f, 1f));

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(textX, boxY + boxH - 26f * s, textW, 20f * s),
                "[ 클릭 / SPACE ]  계속", subPromptStyle, new Color(0.70f, 0.80f, 0.90f, 0.88f));
        }

        private void DrawPistolLaserWarning()
        {
            if (pistolEnemy == null || playerMovement == null || Camera.main == null) return;
            if (trackedBullet != null) return;

            Vector3 muzzleWorld = pistolEnemy.transform.position + new Vector3(-0.52f, 0.75f, 0f);
            Vector3 chestWorld = playerMovement.transform.position + new Vector3(0f, 0.65f, 0f);
            Vector3 sA = Camera.main.WorldToScreenPoint(muzzleWorld);
            Vector3 sB = Camera.main.WorldToScreenPoint(chestWorld);
            if (sA.z < 0f || sB.z < 0f) return;

            float x1 = sA.x;
            float y1 = Screen.height - sA.y;
            float x2 = sB.x;
            float y2 = Screen.height - sB.y;
            float minX = Mathf.Min(x1, x2);
            float width = Mathf.Abs(x2 - x1);
            float avgY = (y1 + y2) * 0.5f;

            float blink = 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 36f);
            Color prev = GUI.color;
            GUI.color = new Color(1.0f, 0.16f, 0.28f, 0.85f * blink);
            GUI.DrawTexture(new Rect(minX, avgY - 1f, width, 2f), CrowHudFontsAndArt.WhiteTex);
            GUI.color = prev;
        }

        private void DrawBulletFreezePrompt(float sw, float sh, float s)
        {
            Color prev = GUI.color;

            // Subtle time-stop cyan/dark vignette frame
            GUI.color = new Color(0.02f, 0.08f, 0.14f, 0.34f);
            GUI.DrawTexture(new Rect(0f, 0f, sw, sh), CrowHudFontsAndArt.WhiteTex);
            GUI.color = prev;

            Vector2 focusScreen = new Vector2(sw * 0.46f, sh * 0.52f);
            if (trackedBullet != null && Camera.main != null)
            {
                Vector3 wp = Camera.main.WorldToScreenPoint(trackedBullet.transform.position);
                focusScreen = new Vector2(wp.x, sh - wp.y);
            }

            // Pulsing target bracket around frozen bullet
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 11f);
            float ringSz = Mathf.Round((44f + 8f * pulse) * s);
            Rect ringRect = new Rect(focusScreen.x - ringSz * 0.5f, focusScreen.y - ringSz * 0.5f, ringSz, ringSz);
            GUI.color = new Color(0.18f, 0.96f, 1.00f, 0.95f);
            DrawCornerBrackets(ringRect, 10f * s, 2.5f);

            // Pixel Left Mouse Click Prompt Card above the frozen bullet
            float cardW = Mathf.Round(292f * s);
            float cardH = Mathf.Round(76f * s);
            float cardX = Mathf.Clamp(Mathf.Round(focusScreen.x - cardW * 0.35f), 20f * s, sw - cardW - 20f * s);
            float cardY = Mathf.Max(68f * s, Mathf.Round(focusScreen.y - cardH - 38f * s));

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(cardX, cardY, cardW, cardH),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.045f, 0.085f, 0.97f),
                new Color(0.35f, 0.90f, 1.00f, 0.95f),
                new Color(0.16f, 0.95f, 1.00f, 1f),
                flushTopEdge: false);

            bool showPressed = Mathf.FloorToInt(Time.unscaledTime * 4f) % 2 == 1;
            Texture2D mouseTex = showPressed ? CrowHudFontsAndArt.MouseLmbPressedTex : CrowHudFontsAndArt.MouseLmbIdleTex;
            float mW = Mathf.Round(34f * s);
            float mH = Mathf.Round(44f * s);
            GUI.color = Color.white;
            GUI.DrawTexture(new Rect(cardX + 18f * s, cardY + (cardH - mH) * 0.5f, mW, mH), mouseTex, ScaleMode.ScaleToFit);
            GUI.color = prev;

            float txtX = cardX + 64f * s;
            float txtW = cardW - 76f * s;
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(txtX, cardY + 12f * s, txtW, 28f * s),
                "탄환 반사!", parryTitleStyle, new Color(0.24f, 0.98f, 1.00f, 1f));

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(txtX, cardY + 41f * s, txtW, 24f * s),
                "[ 마우스 좌클릭 LMB ]", parrySubStyle, new Color(0.95f, 0.98f, 1.00f, 1f));
        }

        private void DrawCombatMiniHints(float sh, float s)
        {
            float w = Mathf.Round(442f * s);
            float h = Mathf.Round(128f * s);
            float x = Mathf.Round(18f * s);
            float y = Mathf.Round(sh - h - 18f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(x, y, w, h),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.038f, 0.068f, 0.90f * combatHintsAlpha),
                new Color(0.22f, 0.44f, 0.62f, 0.72f * combatHintsAlpha),
                new Color(0.14f, 0.90f, 1.00f, 0.85f * combatHintsAlpha),
                flushTopEdge: false);

            DrawHintRow(x + 14f * s, y + 10f * s, "[ A / D ]  이동   ·   [ SPACE ]  점프", "기본 기동", combatHintsAlpha, s);
            DrawHintRow(x + 14f * s, y + 36f * s, "[ 좌클릭 ]  베기   ·   [ SHIFT ]  구르기", "공격 · 회피", combatHintsAlpha, s);
            DrawHintRow(x + 14f * s, y + 62f * s, "[ 우클릭 RMB ]  대시 일섬", "고속 관통 돌진", combatHintsAlpha, s);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x + 14f * s, y + 92f * s, w - 28f * s, 26f * s),
                "TIP  진압봉 적은 1회 방어!  연속 공격 · 일섬으로 격파",
                hintDescStyle, new Color(1.00f, 0.78f, 0.34f, combatHintsAlpha));
        }

        private void DrawHintRow(float x, float y, string keyText, string desc, float alpha, float s)
        {
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x, y, 296f * s, 24f * s),
                keyText, hintKeyStyle, new Color(0.32f, 0.95f, 1.00f, alpha));
            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x + 300f * s, y, 126f * s, 24f * s),
                desc, hintDescStyle, new Color(0.84f, 0.90f, 0.96f, alpha));
        }

        private void DrawExitGuideBanner(float sw, float sh, float s)
        {
            float pulse = 0.72f + 0.28f * Mathf.Sin(Time.unscaledTime * 5.2f);
            float w = Mathf.Round(520f * s);
            float h = Mathf.Round(46f * s);
            float x = Mathf.Round((sw - w) * 0.5f);
            float y = Mathf.Round(sh - 86f * s);

            CrowHudFontsAndArt.DrawTacticalBevelPlate(
                new Rect(x, y, w, h),
                Mathf.Round(9f * s),
                new Color(0.025f, 0.045f, 0.055f, 0.92f),
                new Color(0.24f, 0.98f, 0.62f, 0.75f * pulse),
                new Color(0.24f, 1.00f, 0.64f, pulse),
                flushTopEdge: false);

            CrowHudFontsAndArt.DrawShadowedText(
                new Rect(x, y, w, h),
                "▶▶  검문소 제압 완료  //  우측 슬럼 입구로 진입",
                parryTitleStyle, new Color(0.36f, 1.00f, 0.68f, pulse));
        }

        private static void DrawPortraitFrame(Rect frame, Texture2D tex, Color accent, float s)
        {
            Color prev = GUI.color;
            GUI.color = new Color(0.015f, 0.022f, 0.038f, 1f);
            GUI.DrawTexture(frame, CrowHudFontsAndArt.WhiteTex);

            if (tex != null)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(frame.x + 3f, frame.y + 3f, frame.width - 6f, frame.height - 6f), tex, ScaleMode.ScaleToFit);
            }

            GUI.color = accent;
            DrawCornerBrackets(frame, 10f * s, 2f);
            GUI.color = prev;
        }

        private static void DrawCodecWaveform(float x, float y, bool active, float s)
        {
            Color prev = GUI.color;
            for (int i = 0; i < 8; i++)
            {
                float amp = active
                    ? (0.28f + 0.72f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 16f + i * 0.9f)))
                    : 0.18f;
                float bh = Mathf.Round(16f * s * amp);
                GUI.color = new Color(0.18f, 0.94f, 1.00f, active ? 0.92f : 0.42f);
                GUI.DrawTexture(new Rect(x + i * 9f * s, y + (16f * s - bh) * 0.5f, 5f * s, bh), CrowHudFontsAndArt.WhiteTex);
            }
            GUI.color = prev;
        }

        private static void DrawCornerBrackets(Rect r, float len, float t)
        {
            Texture2D tex = CrowHudFontsAndArt.WhiteTex;
            // Top-Left
            GUI.DrawTexture(new Rect(r.x, r.y, len, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.y, t, len), tex);
            // Top-Right
            GUI.DrawTexture(new Rect(r.xMax - len, r.y, len, t), tex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.y, t, len), tex);
            // Bottom-Left
            GUI.DrawTexture(new Rect(r.x, r.yMax - t, len, t), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - len, t, len), tex);
            // Bottom-Right
            GUI.DrawTexture(new Rect(r.xMax - len, r.yMax - t, len, t), tex);
            GUI.DrawTexture(new Rect(r.xMax - t, r.yMax - len, t, len), tex);
        }

        private void EnsureStyles(float s)
        {
            int key = Mathf.RoundToInt(s * 100f);
            if (speakerStyle != null && cachedScaleKey == key) return;
            cachedScaleKey = key;

            Font boldPixel = CrowHudFontsAndArt.GetDisplayFont();
            Font regPixel = CrowHudFontsAndArt.GetRegularDisplayFont();
            Font compactPixel = CrowHudFontsAndArt.GetCompactFont();

            speakerStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(14, Mathf.RoundToInt(17f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };

            dialogueBodyStyle = new GUIStyle(GUI.skin.label)
            {
                font = regPixel,
                fontSize = Mathf.Max(15, Mathf.RoundToInt(18f * s)),
                fontStyle = FontStyle.Normal,
                wordWrap = true,
                alignment = TextAnchor.UpperLeft
            };

            subPromptStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleLeft
            };

            parryTitleStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(15, Mathf.RoundToInt(19f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            parrySubStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                alignment = TextAnchor.MiddleCenter
            };

            hintKeyStyle = new GUIStyle(GUI.skin.label)
            {
                font = boldPixel,
                fontSize = Mathf.Max(11, Mathf.RoundToInt(13f * s)),
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                alignment = TextAnchor.MiddleLeft
            };

            hintDescStyle = new GUIStyle(GUI.skin.label)
            {
                font = compactPixel,
                fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * s)),
                fontStyle = FontStyle.Normal,
                wordWrap = false,
                alignment = TextAnchor.MiddleLeft
            };
        }

        private void InitProceduralSfx()
        {
            sfxAudio = gameObject.AddComponent<AudioSource>();
            sfxAudio.playOnAwake = false;
            sfxAudio.spatialBlend = 0f;
            sfxAudio.ignoreListenerPause = true;

            clipRadioBlip = BuildBlipClip(1380f, 1620f, 0.032f, 0.25f);
            clipGuardBlip = BuildBlipClip(260f, 210f, 0.038f, 0.28f);
            clipCrowBlip = BuildBlipClip(520f, 440f, 0.035f, 0.24f);
            clipFreezeBass = BuildSweepClip(340f, 65f, 0.28f, 0.55f);
            clipParryClang = BuildMetallicClangClip();
            clipGateUnlock = BuildSweepClip(420f, 960f, 0.22f, 0.45f);
        }

        private void PlaySfx(AudioClip clip, float volume)
        {
            if (sfxAudio == null || clip == null) return;
            sfxAudio.PlayOneShot(clip, volume * GameSettingsManager.SfxVolume);
        }

        private static AudioClip BuildBlipClip(float fStart, float fEnd, float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.Max(64, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float freq = Mathf.Lerp(fStart, fEnd, t);
                phase += (2f * Mathf.PI * freq) / sr;
                float env = (1f - t) * (1f - t);
                data[i] = Mathf.Sign(Mathf.Sin(phase)) * amp * env * 0.55f;
            }
            AudioClip clip = AudioClip.Create("TutBlip", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildSweepClip(float fStart, float fEnd, float duration, float amp)
        {
            const int sr = 22050;
            int samples = Mathf.Max(128, Mathf.RoundToInt(sr * duration));
            float[] data = new float[samples];
            float phase = 0f;
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float freq = Mathf.Lerp(fStart, fEnd, t * t);
                phase += (2f * Mathf.PI * freq) / sr;
                float env = Mathf.Sin(t * Mathf.PI);
                data[i] = Mathf.Sin(phase) * amp * env;
            }
            AudioClip clip = AudioClip.Create("TutSweep", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }

        private static AudioClip BuildMetallicClangClip()
        {
            const int sr = 22050;
            const float dur = 0.24f;
            int samples = Mathf.RoundToInt(sr * dur);
            float[] data = new float[samples];
            for (int i = 0; i < samples; i++)
            {
                float t = (float)i / samples;
                float time = t * dur;
                float env = Mathf.Exp(-time * 16f);
                float tone = Mathf.Sin(2f * Mathf.PI * 1950f * time) * 0.45f +
                             Mathf.Sin(2f * Mathf.PI * 3120f * time) * 0.35f +
                             Mathf.Sin(2f * Mathf.PI * 680f * time) * 0.20f;
                data[i] = tone * env * 0.7f;
            }
            AudioClip clip = AudioClip.Create("TutClang", samples, 1, sr, false);
            clip.SetData(data, 0);
            return clip;
        }
    }
}
