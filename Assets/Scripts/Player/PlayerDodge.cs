using System.Collections;

using UnityEngine;

using UnityEngine.InputSystem;

using CROW.Combat;

using CROW.Environment;



namespace CROW.Player

{

    [RequireComponent(typeof(Rigidbody2D), typeof(PlayerMovement))]

    public class PlayerDodge : MonoBehaviour

    {

        [Header("Dodge Settings")]

        [SerializeField] private float dashSpeed = 18f;

        [SerializeField] private float dashDuration = 0.22f;

        [SerializeField] private float dashCooldown = 0.32f;

        [SerializeField] private float dodgeBufferTime = 0.15f;

        [SerializeField] private float iFrameDuration = 0.22f;



        [Header("Visual & Ghost Settings")]

        [SerializeField] private float dodgeAlpha = 0.4f;

        [SerializeField] private float ghostSpawnInterval = 0.045f;

        [SerializeField] private float ghostLifetime = 0.2f;

        [SerializeField] private Color ghostTintColor = new Color(0.65f, 0.95f, 1f, 0.45f);



        [Header("References")]

        [SerializeField] private GameObject hurtboxObject;

        [SerializeField] private MeshRenderer playerMeshRenderer;

        [SerializeField] private SpriteRenderer playerSpriteRenderer;



        private Rigidbody2D rb;

        private PlayerMovement playerMovement;

        private PlayerAttack playerAttack;

        private PlayerVisualFeedback visualFeedback;

        private KnockbackReceiver knockbackReceiver;

        private MeshFilter playerMeshFilter;

        private CROW_Controls controls;

        private MaterialPropertyBlock propBlock;



        private Color originalColor = Color.white;

        private float defaultGravityScale = 3.5f;

        private float lastDodgeTime = -999f;

        private float dodgeBufferCounter;

        private float sKeyRecentPressTimer;

        private float lastHorizontalKeyDir;

        private const float SimultaneousKeyGraceWindow = 0.08f;

        private bool isDodging;

        private Coroutine activeDodgeRoutine;

        private PlayerSkill_DashSlash playerDashSkill;



        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");

        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");



        public bool IsDodging => isDodging;

        public bool IsInputBlocked { get; set; }



        private void Awake()

        {

            rb = GetComponent<Rigidbody2D>();

            playerMovement = GetComponent<PlayerMovement>();

            playerAttack = GetComponent<PlayerAttack>();

            visualFeedback = GetComponent<PlayerVisualFeedback>();

            knockbackReceiver = GetComponent<KnockbackReceiver>();

            controls = new CROW_Controls();

            propBlock = new MaterialPropertyBlock();



            if (rb != null)

            {

                defaultGravityScale = rb.gravityScale;

            }



            if (hurtboxObject == null)

            {

                Transform hb = transform.Find("Hurtbox");

                if (hb != null) hurtboxObject = hb.gameObject;

            }

            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = visualFeedback != null ? visualFeedback.PlayerSpriteRenderer : null;
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponent<SpriteRenderer>();
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }



            if (playerMeshRenderer == null)

            {

                if (visualFeedback != null && visualFeedback.BodyRenderer != null)

                {

                    playerMeshRenderer = visualFeedback.BodyRenderer;

                }

                else

                {

                    Transform body = transform.Find("VisualRoot/Body");

                    if (body == null) body = transform.Find("Cube");

                    if (body != null)

                    {

                        playerMeshRenderer = body.GetComponent<MeshRenderer>();

                    }

                }

            }



            if (playerMeshRenderer != null)

            {

                playerMeshFilter = playerMeshRenderer.GetComponent<MeshFilter>();

                if (playerMeshRenderer.sharedMaterial != null)

                {

                    if (playerMeshRenderer.sharedMaterial.HasProperty(BaseColorProp))

                    {

                        originalColor = playerMeshRenderer.sharedMaterial.GetColor(BaseColorProp);

                    }

                    else if (playerMeshRenderer.sharedMaterial.HasProperty(LegacyColorProp))

                    {

                        originalColor = playerMeshRenderer.sharedMaterial.GetColor(LegacyColorProp);

                    }

                }

            }

        }



        private void OnEnable()

        {

            if (controls == null)
            {
                controls = new CROW_Controls();
            }

            if (rb == null) rb = GetComponent<Rigidbody2D>();
            if (playerMovement == null) playerMovement = GetComponent<PlayerMovement>();
            if (playerAttack == null) playerAttack = GetComponent<PlayerAttack>();
            if (visualFeedback == null) visualFeedback = GetComponent<PlayerVisualFeedback>();
            if (knockbackReceiver == null) knockbackReceiver = GetComponent<KnockbackReceiver>();
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            controls.Enable();

            controls.Newactionmap.Dash.performed -= OnDashPerformed;
            controls.Newactionmap.Dash.performed += OnDashPerformed;

        }



        private void OnDisable()

        {

            if (controls != null)
            {
                controls.Newactionmap.Dash.performed -= OnDashPerformed;

                controls.Disable();
            }



            ForceRestoreState();

        }



        private void OnDestroy()

        {

            ForceRestoreState();

            controls?.Dispose();

        }



        private void Update()

        {

            if (playerDashSkill == null) playerDashSkill = GetComponent<PlayerSkill_DashSlash>();

            // 돌진 베기 조준 중(IsAiming)에는 우클릭 조준 유지를 위해 회피를 막되,
            // 돌진 베기 비처치 후딜(IsPostDelay) 중에는 방어적 회피 탈출을 허용한다.
            if (IsInputBlocked || (playerMovement != null && (playerMovement.IsStunned || !playerMovement.CanMove)) || (playerDashSkill != null && playerDashSkill.IsAiming))

            {

                dodgeBufferCounter = 0f;

                sKeyRecentPressTimer = 0f;

                return;

            }

            if (sKeyRecentPressTimer > 0f)

            {

                sKeyRecentPressTimer = Mathf.Max(0f, sKeyRecentPressTimer - Time.unscaledDeltaTime);

            }

            // A/D 키 동시 겹침 시에도 방향 입력이 상쇄되지 않도록 최근 눌린 좌/우 방향을 추적

            Keyboard kb = Keyboard.current;

            bool aHeld = kb != null && kb.aKey.isPressed;

            bool dHeld = kb != null && kb.dKey.isPressed;

            bool aPressed = kb != null && kb.aKey.wasPressedThisFrame;

            bool dPressed = kb != null && kb.dKey.wasPressedThisFrame;

            bool sHeld = kb != null && kb.sKey.isPressed;

            bool sPressedThisFrame = kb != null && kb.sKey.wasPressedThisFrame;

            if (aPressed) lastHorizontalKeyDir = -1f;

            if (dPressed) lastHorizontalKeyDir = 1f;

            if (!aHeld && !dHeld) lastHorizontalKeyDir = 0f;

            else if (aHeld && !dHeld) lastHorizontalKeyDir = -1f;

            else if (dHeld && !aHeld) lastHorizontalKeyDir = 1f;

            if (sPressedThisFrame)

            {

                sKeyRecentPressTimer = SimultaneousKeyGraceWindow;

            }

            if (dodgeBufferCounter > 0f)

            {

                dodgeBufferCounter -= Time.unscaledDeltaTime;

                TryExecuteBufferedDodge();

            }

            // 방향키(A 또는 D) + S 입력 시 계단·발판·평지 어디서든 회피 발동
            // 1) A/D 홀드 중 S 입력 (A+D 동시 겹침 포함)
            // 2) S를 누른 직후(0.08s 유예) 또는 S 홀드 상태에서 A/D를 누른 경우 (동시 입력 프레임 순서 오차 흡수)
            Vector2 moveInput = controls.Newactionmap.Newaction.ReadValue<Vector2>();

            bool anyHorizontalHeld = aHeld || dHeld || Mathf.Abs(moveInput.x) > 0.1f;

            bool horizontalJustPressed = aPressed || dPressed;

            bool dodgeComboTriggered = (anyHorizontalHeld && sPressedThisFrame) ||

                                       ((sKeyRecentPressTimer > 0f || sHeld) && horizontalJustPressed);

            if (dodgeComboTriggered)

            {

                sKeyRecentPressTimer = 0f;

                if (playerMovement != null)

                {

                    playerMovement.CancelPendingDropThrough();

                }

                dodgeBufferCounter = dodgeBufferTime;

                TryExecuteBufferedDodge();

            }

        }



        private void OnDashPerformed(InputAction.CallbackContext context)

        {

            if (IsInputBlocked || (playerMovement != null && (playerMovement.IsStunned || !playerMovement.CanMove))) return;

            if (playerDashSkill == null) playerDashSkill = GetComponent<PlayerSkill_DashSlash>();

            if (playerDashSkill != null && (playerDashSkill.IsAiming || playerDashSkill.IsPostDelay)) return;

            if (playerMovement != null && playerMovement.IsWallSliding)
            {
                playerMovement.DetachFromWall(0.25f);
                return;
            }

            dodgeBufferCounter = dodgeBufferTime;

            TryExecuteBufferedDodge();

        }



        private void TryExecuteBufferedDodge()

        {

            if (isDodging) return;

            if (Time.unscaledTime < lastDodgeTime + dashCooldown) return;

            if (playerDashSkill == null) playerDashSkill = GetComponent<PlayerSkill_DashSlash>();

            if (playerDashSkill != null && playerDashSkill.IsAiming) return;

            // 공중 회피 차단: 오직 지상(IsGrounded)에서만 발동 (체공 중 누른 입력은 착지 시 버퍼로 발동)

            if (playerMovement != null)
            {
                playerMovement.RefreshGrounded();

                if (!playerMovement.IsGrounded || playerMovement.IsStunned || !playerMovement.CanMove) return;

                playerMovement.CancelPendingDropThrough();
                playerMovement.ClearCrouchForDodge();
                playerMovement.IsStaggered = false;
            }

            if (knockbackReceiver != null && knockbackReceiver.IsKnockedBack)
            {
                knockbackReceiver.ClearKnockback();
            }



            // 공격 도중 회피 입력 시 공격 즉시 캔슬 후 회피 전환

            if (playerAttack == null) playerAttack = GetComponent<PlayerAttack>();
            if (playerAttack != null && playerAttack.IsAttacking)

            {

                playerAttack.CancelAttackForDodge();

            }



            dodgeBufferCounter = 0f;

            activeDodgeRoutine = StartCoroutine(ExecuteDodgeRoutine());

        }



        private IEnumerator ExecuteDodgeRoutine()

        {

            isDodging = true;

            lastDodgeTime = Time.unscaledTime;



            // 1. 회피 방향 결정 (최근 눌린 A/D 키 우선 -> 이동 입력 -> 바라보는 정면 방향)

            Vector2 moveInput = controls.Newactionmap.Newaction.ReadValue<Vector2>();

            float dodgeDir;

            if (Mathf.Abs(lastHorizontalKeyDir) > 0.01f)

            {

                dodgeDir = Mathf.Sign(lastHorizontalKeyDir);

                if (playerMovement != null)

                {

                    playerMovement.FacingDirection = dodgeDir;

                }

            }

            else if (Mathf.Abs(moveInput.x) > 0.01f)

            {

                dodgeDir = Mathf.Sign(moveInput.x);

                if (playerMovement != null)

                {

                    playerMovement.FacingDirection = dodgeDir;

                }

            }

            else

            {

                dodgeDir = playerMovement != null ? playerMovement.FacingDirection : 1f;

            }



            // 2. 점프/이동/중력 간섭 차단

            if (playerMovement != null)

            {

                playerMovement.ClearJumpBuffer();

                playerMovement.IsDashing = true;

            }



            StairPlatform currentStair = (playerMovement != null) ? playerMovement.ActiveStair : null;

            if (currentStair == null && playerMovement != null)

            {

                currentStair = playerMovement.TryEngageStairForDash(dodgeDir);

            }



            float dashVy = 0f;

            if (currentStair != null)

            {

                // 계단 탑승 중 회피 시 30도 경사면을 따라 대각선으로 자연스럽게 주행

                float ascendDir = currentStair.AscendDirectionX;

                dashVy = dodgeDir * ascendDir * 0.57735f * dashSpeed;

            }



            rb.gravityScale = 0f;

            rb.linearVelocity = new Vector2(dodgeDir * dashSpeed, dashVy);

            CROW.Audio.SfxManager.Play(CROW.Audio.SfxId.DodgeDash, 0.84f, 0.95f, 1.06f, 0.05f, respectSlowMoPitch: false);



            // 3. 무적 프레임(Hurtbox 비활성화) 활성화 (몸체 관통은 상시 적용됨)

            if (hurtboxObject != null)

            {

                hurtboxObject.SetActive(false);

            }



            // 4. 무릎 슬라이드 애니메이션 트리거, 반투명(Alpha 0.4) 처리 및 첫 잔상 생성
            if (playerMovement != null)
            {
                playerMovement.TriggerDodgeAnimation(dodgeDir);
            }

            SetPlayerAlpha(dodgeAlpha);

            SpawnGhostAfterimage();



            float elapsed = 0f;

            float ghostTimer = 0f;

            bool iFrameRestored = false;



            while (elapsed < dashDuration)

            {

                float dt = Time.deltaTime;

                elapsed += dt;

                ghostTimer += dt;



                // 평지에서 회피를 시작했더라도 회피 진행 중 계단 경사면 진입부에 도달한 경우 동적으로 계단 탑승

                if (currentStair == null && playerMovement != null)

                {

                    currentStair = playerMovement.TryEngageStairForDash(dodgeDir);

                    if (currentStair != null)

                    {

                        float ascendDir = currentStair.AscendDirectionX;

                        dashVy = dodgeDir * ascendDir * 0.57735f * dashSpeed;



                        Vector2 currentPos = rb != null ? rb.position : (Vector2)transform.position;

                        if (currentPos.x >= currentStair.StairCollider.bounds.min.x - 0.05f &&

                            currentPos.x <= currentStair.StairCollider.bounds.max.x + 0.05f)

                        {

                            float surfaceY = currentStair.GetSurfaceYAt(currentPos.x);

                            if (rb != null)

                            {

                                rb.position = new Vector2(currentPos.x, surfaceY);

                                transform.position = rb.position;

                            }

                        }

                    }

                }



                // 계단 상단/하단 끝 도달 시 초과 비행(점프 발사 현상) 방지 및 평지 수평 주행 전환

                if (currentStair != null && currentStair.StairCollider != null)

                {

                    Bounds sBounds = currentStair.StairCollider.bounds;

                    float ascendDir = currentStair.AscendDirectionX;

                    bool movingUp = (dodgeDir * ascendDir > 0.1f);

                    bool movingDown = (dodgeDir * ascendDir < -0.1f);



                    Vector2 currentPos = rb != null ? rb.position : (Vector2)transform.position;

                    float topEntryX = ascendDir > 0f ? sBounds.max.x : sBounds.min.x;

                    float bottomEntryX = ascendDir > 0f ? sBounds.min.x : sBounds.max.x;



                    bool inStairSlope = (currentPos.x >= sBounds.min.x - 0.05f && currentPos.x <= sBounds.max.x + 0.05f);



                    if (movingDown)

                    {

                        // 계단 상단 바닥에서 계단면으로 진입할 때 경사면 높이로 밀착

                        if (inStairSlope)

                        {

                            float surfaceY = currentStair.GetSurfaceYAt(currentPos.x);

                            if (currentPos.y > surfaceY + 0.05f)

                            {

                                if (rb != null)

                                {

                                    rb.position = new Vector2(currentPos.x, surfaceY);

                                    transform.position = rb.position;

                                }

                            }

                        }



                        bool reachedBottom = (ascendDir > 0f ? currentPos.x <= bottomEntryX : currentPos.x >= bottomEntryX) || (currentPos.y <= currentStair.BottomY);

                        if (reachedBottom)

                        {

                            dashVy = 0f;

                            if (rb != null)

                            {

                                rb.position = new Vector2(currentPos.x, currentStair.BottomY);

                                transform.position = rb.position;

                            }

                            if (playerMovement != null) playerMovement.DismountStair();

                            currentStair = null;

                        }

                    }

                    else if (movingUp)

                    {

                        // 계단 하단 바닥에서 등판 진입할 때 경사면 높이 추종

                        if (inStairSlope)

                        {

                            float surfaceY = currentStair.GetSurfaceYAt(currentPos.x);

                            if (currentPos.y < surfaceY - 0.05f)

                            {

                                if (rb != null)

                                {

                                    rb.position = new Vector2(currentPos.x, surfaceY);

                                    transform.position = rb.position;

                                }

                            }

                        }



                        bool reachedTop = (ascendDir > 0f ? currentPos.x >= topEntryX : currentPos.x <= topEntryX) || (currentPos.y >= currentStair.TopY);

                        if (reachedTop)

                        {

                            dashVy = 0f;

                            if (rb != null)

                            {

                                rb.position = new Vector2(currentPos.x, currentStair.TopY);

                                transform.position = rb.position;

                            }

                            if (playerMovement != null) playerMovement.DismountStair();

                            currentStair = null;

                        }

                    }

                }



                rb.linearVelocity = new Vector2(dodgeDir * dashSpeed, dashVy);



                if (!iFrameRestored && elapsed >= iFrameDuration)

                {

                    iFrameRestored = true;

                    if (hurtboxObject != null)

                    {

                        hurtboxObject.SetActive(true);

                    }

                }



                if (ghostTimer >= ghostSpawnInterval)

                {

                    ghostTimer -= ghostSpawnInterval;

                    SpawnGhostAfterimage();

                }



                yield return null;

            }



            // 5. 회피 종료 및 물리/비주얼 완전 복원 (Zero-Slide 정지)

            if (hurtboxObject != null)

            {

                hurtboxObject.SetActive(true);

            }

            SetPlayerAlpha(1f);



            rb.gravityScale = defaultGravityScale;

            rb.linearVelocity = Vector2.zero;



            if (playerMovement != null)

            {

                playerMovement.IsDashing = false;

                playerMovement.RefreshGrounded();

                playerMovement.EndDodgeAnimation();

            }



            isDodging = false;

            activeDodgeRoutine = null;

        }



        private void ForceRestoreState()

        {

            if (isDodging)

            {

                if (hurtboxObject != null) hurtboxObject.SetActive(true);

                SetPlayerAlpha(1f);

                if (rb != null) rb.gravityScale = defaultGravityScale;

                if (playerMovement != null)
                {
                    playerMovement.IsDashing = false;
                    playerMovement.CancelDodgeAnimation();
                }

                isDodging = false;

            }

        }



        public void CancelDodge()
        {
            if (activeDodgeRoutine != null)
            {
                StopCoroutine(activeDodgeRoutine);
                activeDodgeRoutine = null;
            }

            isDodging = false;
            dodgeBufferCounter = 0f;

            if (hurtboxObject != null)
            {
                hurtboxObject.SetActive(true);
            }

            SetPlayerAlpha(1f);

            if (rb != null)
            {
                rb.gravityScale = defaultGravityScale;
                rb.linearVelocity = Vector2.zero;
            }

            if (playerMovement != null)
            {
                playerMovement.ClearJumpBuffer();
                playerMovement.IsDashing = false;
                playerMovement.RefreshGrounded();
                playerMovement.CancelDodgeAnimation();
            }
        }

        public void ResetDodgeState()

        {

            if (activeDodgeRoutine != null)

            {

                StopCoroutine(activeDodgeRoutine);

                activeDodgeRoutine = null;

            }



            isDodging = false;

            IsInputBlocked = false;

            lastDodgeTime = -999f;

            dodgeBufferCounter = 0f;



            if (hurtboxObject != null)

            {

                hurtboxObject.SetActive(true);

            }



            SetPlayerAlpha(1f);



            if (rb != null)

            {

                rb.gravityScale = (playerMovement != null && playerMovement.IsClimbingStairs) ? 0f : defaultGravityScale;

            }



            if (playerMovement != null)

            {

                playerMovement.IsDashing = false;
                playerMovement.CancelDodgeAnimation();

            }

        }



        private void SetPlayerAlpha(float alpha)

        {

            if (visualFeedback != null)

            {

                visualFeedback.SetAlpha(alpha);

                return;

            }



            if (playerMeshRenderer == null) return;



            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            Color c = new Color(originalColor.r, originalColor.g, originalColor.b, alpha);

            playerMeshRenderer.GetPropertyBlock(propBlock);

            propBlock.SetColor(BaseColorProp, c);

            propBlock.SetColor(LegacyColorProp, c);

            playerMeshRenderer.SetPropertyBlock(propBlock);

        }



        private void SpawnGhostAfterimage()
        {
            if (playerSpriteRenderer == null)
            {
                playerSpriteRenderer = visualFeedback != null ? visualFeedback.PlayerSpriteRenderer : null;
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponent<SpriteRenderer>();
                if (playerSpriteRenderer == null) playerSpriteRenderer = GetComponentInChildren<SpriteRenderer>();
            }

            if (playerSpriteRenderer != null && playerSpriteRenderer.sprite != null)
            {
                Color accentColor = visualFeedback != null ? visualFeedback.ActiveAccentColor : ghostTintColor;
                Color silhouetteTint = Color.Lerp(accentColor, Color.white, 0.22f);
                DodgeGhostFadeVfx.SpawnSprite(
                    playerSpriteRenderer,
                    accentColor,
                    silhouetteTint,
                    ghostTintColor.a,
                    ghostLifetime
                );
                return;
            }

            if (playerMeshRenderer == null || playerMeshFilter == null) return;
            DodgeGhostFadeVfx.Spawn(playerMeshRenderer.transform, playerMeshFilter, playerMeshRenderer, ghostTintColor, ghostLifetime);
        }
    }

    public class DodgeGhostFadeVfx : MonoBehaviour
    {
        private static readonly System.Collections.Generic.List<DodgeGhostFadeVfx> s_GhostPool = new System.Collections.Generic.List<DodgeGhostFadeVfx>(8);

        public static void DespawnAll()
        {
            for (int i = 0; i < s_GhostPool.Count; i++)
            {
                if (s_GhostPool[i] != null && s_GhostPool[i].gameObject.activeSelf)
                {
                    s_GhostPool[i].gameObject.SetActive(false);
                }
            }
        }

        private static DodgeGhostFadeVfx AcquirePooledGhost()
        {
            for (int i = 0; i < s_GhostPool.Count; i++)
            {
                if (s_GhostPool[i] != null && !s_GhostPool[i].gameObject.activeSelf)
                {
                    return s_GhostPool[i];
                }
            }

            GameObject go = new GameObject("PlayerDodge_Ghost");
            DodgeGhostFadeVfx ghost = go.AddComponent<DodgeGhostFadeVfx>();
            s_GhostPool.Add(ghost);
            return ghost;
        }

        public static DodgeGhostFadeVfx SpawnSprite(
            SpriteRenderer srcSr,
            Color accentColor,
            Color silhouetteTint,
            float startAlpha,
            float ghostLifetime)
        {
            DodgeGhostFadeVfx ghost = AcquirePooledGhost();

            Transform srcTr = srcSr.transform;
            ghost.transform.SetPositionAndRotation(
                new Vector3(srcTr.position.x, srcTr.position.y, srcTr.position.z + 0.04f),
                srcTr.rotation
            );
            ghost.transform.localScale = srcTr.lossyScale;

            if (ghost.cachedMeshRenderer != null) ghost.cachedMeshRenderer.enabled = false;

            SpriteRenderer gSr = ghost.cachedSpriteRenderer;
            if (gSr == null)
            {
                gSr = ghost.gameObject.AddComponent<SpriteRenderer>();
                ghost.cachedSpriteRenderer = gSr;
            }
            gSr.enabled = true;
            gSr.sprite = srcSr.sprite;
            gSr.flipX = srcSr.flipX;
            gSr.flipY = srcSr.flipY;
            gSr.sharedMaterial = srcSr.sharedMaterial;
            gSr.sortingLayerID = srcSr.sortingLayerID;
            gSr.sortingOrder = srcSr.sortingOrder - 1;

            ghost.gameObject.SetActive(true);
            ghost.InitializeSprite(gSr, accentColor, silhouetteTint, startAlpha, ghostLifetime);
            return ghost;
        }

        public static DodgeGhostFadeVfx Spawn(Transform srcTransform, MeshFilter srcMf, MeshRenderer srcMr, Color ghostTintColor, float ghostLifetime)
        {
            DodgeGhostFadeVfx ghost = AcquirePooledGhost();

            ghost.transform.SetPositionAndRotation(
                new Vector3(srcTransform.position.x, srcTransform.position.y, srcTransform.position.z + 0.05f),
                srcTransform.rotation
            );
            ghost.transform.localScale = srcTransform.lossyScale;

            if (ghost.cachedSpriteRenderer != null) ghost.cachedSpriteRenderer.enabled = false;

            MeshFilter gMf = ghost.cachedMeshFilter;
            if (gMf == null)
            {
                gMf = ghost.gameObject.AddComponent<MeshFilter>();
                ghost.cachedMeshFilter = gMf;
            }
            if (srcMf != null) gMf.sharedMesh = srcMf.sharedMesh;

            MeshRenderer gMr = ghost.cachedMeshRenderer;
            if (gMr == null)
            {
                gMr = ghost.gameObject.AddComponent<MeshRenderer>();
                ghost.cachedMeshRenderer = gMr;
            }
            gMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            gMr.receiveShadows = false;
            gMr.enabled = true;
            if (srcMr != null) gMr.sharedMaterial = srcMr.sharedMaterial;

            ghost.gameObject.SetActive(true);
            ghost.Initialize(gMr, ghostTintColor, ghostLifetime);
            return ghost;
        }

        private SpriteRenderer cachedSpriteRenderer;
        private MeshRenderer cachedMeshRenderer;
        private MeshFilter cachedMeshFilter;
        private SpriteRenderer targetSpriteRenderer;
        private MeshRenderer targetRenderer;
        private MaterialPropertyBlock propBlock;
        private Color baseColor;
        private float startAlpha = 0.45f;
        private float duration = 0.2f;
        private float elapsed;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");
        private static readonly int AccentColorProp = Shader.PropertyToID("_AccentColor");
        private static readonly int FlashColorProp = Shader.PropertyToID("_FlashColor");

        public void InitializeSprite(SpriteRenderer sr, Color accentColor, Color silhouetteTint, float initialAlpha, float lifeTime)
        {
            targetSpriteRenderer = sr;
            targetRenderer = null;
            startAlpha = Mathf.Clamp01(initialAlpha);
            duration = Mathf.Max(0.05f, lifeTime);
            elapsed = 0f;

            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            Color linAccent = accentColor.linear;
            Color linFlash = silhouetteTint.linear;

            sr.GetPropertyBlock(propBlock);
            propBlock.SetColor(AccentColorProp, new Color(linAccent.r, linAccent.g, linAccent.b, 1f));
            propBlock.SetColor(FlashColorProp, new Color(linFlash.r, linFlash.g, linFlash.b, 0.72f));
            sr.SetPropertyBlock(propBlock);

            ApplyAlpha(startAlpha);
        }

        public void Initialize(MeshRenderer renderer, Color startColor, float lifeTime)
        {
            targetRenderer = renderer;
            targetSpriteRenderer = null;
            baseColor = startColor;
            startAlpha = startColor.a;
            duration = Mathf.Max(0.05f, lifeTime);
            elapsed = 0f;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            ApplyAlpha(baseColor.a);
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            ApplyAlpha(Mathf.Lerp(startAlpha, 0f, t));

            if (elapsed >= duration)
            {
                gameObject.SetActive(false);
            }
        }

        private void ApplyAlpha(float alpha)
        {
            if (targetSpriteRenderer != null)
            {
                targetSpriteRenderer.color = new Color(1f, 1f, 1f, alpha);
                return;
            }

            if (targetRenderer == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            targetRenderer.GetPropertyBlock(propBlock);

            Color c = baseColor;
            c.a = alpha;

            propBlock.SetColor(BaseColorProp, c);
            propBlock.SetColor(LegacyColorProp, c);
            targetRenderer.SetPropertyBlock(propBlock);
        }
    }
}