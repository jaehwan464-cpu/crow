using System;
using System.Collections;
using UnityEngine;
using CROW.Combat;

namespace CROW.Enemy
{
    public enum EnemyWeaponStyle
    {
        Knife,
        Baton,
        Pistol,
        SMG,
        Shield
    }

    [RequireComponent(typeof(EnemyBase))]
    public class EnemyVisualFeedback : MonoBehaviour
    {
        [Header("Archetype & Style")]
        [SerializeField] private EnemyWeaponStyle weaponStyle = EnemyWeaponStyle.Knife;

        [Header("Part References")]
        [SerializeField] private Transform visualRoot;
        [SerializeField] private SpriteRenderer spriteRenderer;
        [SerializeField] private Animator spriteAnimator;
        [SerializeField] private MeshRenderer bodyRenderer;
        [SerializeField] private MeshRenderer visorRenderer;
        [SerializeField] private Transform weaponTransform;
        [SerializeField] private MeshRenderer weaponRenderer;
        [SerializeField] private Transform stunIndicator;
        [SerializeField] private LineRenderer aimLaser;

        [Header("Base Palette")]
        [SerializeField] private Color bodyBaseColor = new Color(0.38f, 0.07f, 0.1f, 1f);
        [SerializeField] private Color bodyGuardBrokenColor = new Color(0.28f, 0.45f, 0.52f, 1f);
        [SerializeField] private Color visorBaseColor = new Color(1f, 0.2f, 0.25f, 1f);
        [SerializeField] private Color weaponBaseColor = new Color(0.82f, 0.85f, 0.9f, 1f);

        [Header("Procedural Feedback Settings")]
        [SerializeField] private float windupBlinkSpeed = 24f;
        [SerializeField] private float attackTweenDuration = 0.12f;
        [SerializeField] private float groggyWobbleFrequency = 52f;
        [SerializeField] private float groggyWobbleAngle = 5f;
        [SerializeField] private float deathFlashDuration = 0.11f;
        [SerializeField] private float laserMaxDistance = 18f;

        /// <summary>
        /// 사망 시 붉은 플래시 연출 직후 호출되는 이벤트 (추후 파편/산산조각 VFX 연동용)
        /// </summary>
        public event Action<Vector3> OnDeathVisualCompleted;

        private EnemyBase enemyBase;
        private MaterialPropertyBlock propBlock;
        private MeshRenderer[] stunBarRenderers;
        private OverheadBarVisual groggyBar;

        private Vector3 weaponIdleLocalPos;
        private Quaternion weaponIdleLocalRot;
        private Vector3 weaponIdleLocalScale;
        private Vector3 spriteIdleLocalPos = new Vector3(0f, -0.65f, 0f);
        private int spriteIdleSortingOrder = 25;
        private Vector3 visualRootIdleLocalPos = Vector3.zero;
        private Vector3 visualRootIdleScale = Vector3.one;
        private int lastAppliedMoveState = -1;

        private Coroutine deathRoutine;
        private Coroutine guardFlashRoutine;

        private float attackTweenTimer;
        private float batonGuardBreakTimer;
        private float shieldBlockTimer;
        private float shieldRepelTimer;
        private bool isAttackTweenActive;
        private bool hasArmor = true;
        private int groundLayerMask;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");
        private static readonly int OutfitModeProp = Shader.PropertyToID("_OutfitMode");
        private static readonly int WoundLevelProp = Shader.PropertyToID("_WoundLevel");
        private static Material s_SharedOutfitMaterial;
        private static Sprite s_HardHatSprite;
        private static Sprite s_MilitaryHelmetSprite;

        private SpriteRenderer headgearRenderer;
        private EnemyOutfitVariant activeOutfitVariant = EnemyOutfitVariant.DefaultSlum;
        private bool headgearDetached;
        private Vector3 headgearDetachedLocalPos;
        private Vector2 headgearDetachedVel;
        private float headgearDetachedAngle;
        private float headgearWorkBobPhase;
        private static readonly int MoveStateHash = Animator.StringToHash("MoveState");
        private static readonly int CancelAttackHash = Animator.StringToHash("CancelAttack");
        private static readonly int WindupStateHash = Animator.StringToHash("Enemy_Knife_Windup");
        private static readonly int AttackStateHash = Animator.StringToHash("Enemy_Knife_Attack");
        private static readonly RaycastHit2D[] s_LaserHits = new RaycastHit2D[8];
        private const float KnifeAttackSpriteAlignOffsetX = 0.22f;

        private static readonly Color WindupYellow = new Color(1f, 0.92f, 0.15f, 1f);
        private static readonly Color GroggyGrayBody = new Color(0.42f, 0.42f, 0.46f, 1f);
        private static readonly Color GroggyGraySub = new Color(0.3f, 0.3f, 0.33f, 1f);
        private static readonly Color DeathCrimson = new Color(1f, 0.15f, 0.15f, 1f);
        private static readonly Color StunRingYellow = new Color(1f, 0.88f, 0.12f, 1f);

        private void Awake()
        {
            enemyBase = GetComponent<EnemyBase>();
            propBlock = new MaterialPropertyBlock();

            int gLayer = LayerMask.NameToLayer("Ground");
            groundLayerMask = gLayer != -1 ? (1 << gLayer) : 0;

            AutoBindReferences();
            CacheRestingPose();
            ApplyFacingFlip(enemyBase != null ? enemyBase.FacingDirection : -1f);
            ApplyIdleVisuals();
            if (enemyBase != null)
            {
                ApplyOutfitVariant(enemyBase.OutfitVariant);
            }
        }

        private void OnValidate()
        {
            AutoBindReferences();
        }

        private void OnEnable()
        {
            if (enemyBase == null)
            {
                enemyBase = GetComponent<EnemyBase>();
            }

            if (enemyBase != null)
            {
                enemyBase.OnStateChanged += HandleStateChanged;
                enemyBase.OnFacingChanged += ApplyFacingFlip;
                enemyBase.OnArmorStateChanged += HandleArmorStateChanged;
            }
        }

        private void OnDisable()
        {
            if (enemyBase != null)
            {
                enemyBase.OnStateChanged -= HandleStateChanged;
                enemyBase.OnFacingChanged -= ApplyFacingFlip;
                enemyBase.OnArmorStateChanged -= HandleArmorStateChanged;
            }
        }

        private void AutoBindReferences()
        {
            if (visualRoot == null)
            {
                visualRoot = transform.Find("VisualRoot");
            }

            if (visualRoot != null)
            {
                if (spriteRenderer == null)
                {
                    Transform ks = visualRoot.Find("KnifeSprite");
                    if (ks == null) ks = visualRoot.Find("BatonSprite");
                    if (ks == null) ks = visualRoot.Find("PistolSprite");
                    if (ks == null) ks = visualRoot.Find("SmgSprite");
                    if (ks == null) ks = visualRoot.Find("ShieldSprite");
                    if (ks != null) spriteRenderer = ks.GetComponent<SpriteRenderer>();
                    if (spriteRenderer == null) spriteRenderer = visualRoot.GetComponentInChildren<SpriteRenderer>(true);
                }

                if (spriteAnimator == null && spriteRenderer != null)
                {
                    spriteAnimator = spriteRenderer.GetComponent<Animator>();
                    if (spriteAnimator == null) spriteAnimator = visualRoot.GetComponentInChildren<Animator>(true);
                }

                if (bodyRenderer == null)
                {
                    Transform b = visualRoot.Find("Body");
                    if (b != null) bodyRenderer = b.GetComponent<MeshRenderer>();
                }

                if (visorRenderer == null)
                {
                    Transform v = visualRoot.Find("EyeVisor");
                    if (v != null) visorRenderer = v.GetComponent<MeshRenderer>();
                }

                if (weaponTransform == null)
                {
                    Transform wk = visualRoot.Find("Weapon_Knife");
                    if (wk == null) wk = visualRoot.Find("Weapon_Baton");
                    if (wk == null) wk = visualRoot.Find("Weapon_Gun");
                    if (wk == null) wk = visualRoot.Find("Weapon_SMG");
                    if (wk == null) wk = visualRoot.Find("Weapon_Shield");
                    weaponTransform = wk;
                }
            }

            if (weaponTransform != null && weaponRenderer == null)
            {
                weaponRenderer = weaponTransform.GetComponent<MeshRenderer>();
            }
            if (spriteRenderer != null && weaponRenderer != null)
            {
                weaponRenderer.enabled = false;
            }

            if (weaponTransform != null && aimLaser == null)
            {
                aimLaser = weaponTransform.GetComponent<LineRenderer>();
            }
            if (aimLaser != null) aimLaser.enabled = false;

            if (stunIndicator == null)
            {
                stunIndicator = transform.Find("StunIndicator");
            }

            if (stunIndicator != null)
            {
                stunBarRenderers = stunIndicator.GetComponentsInChildren<MeshRenderer>(true);
            }
        }

        private void CacheRestingPose()
        {
            if (visualRoot != null)
            {
                visualRootIdleLocalPos = visualRoot.localPosition;
                visualRootIdleScale = new Vector3(
                    Mathf.Abs(visualRoot.localScale.x) > 0.001f ? Mathf.Abs(visualRoot.localScale.x) : 1f,
                    visualRoot.localScale.y,
                    visualRoot.localScale.z
                );
            }

            if (spriteRenderer != null)
            {
                spriteIdleLocalPos = spriteRenderer.transform.localPosition;
                spriteIdleSortingOrder = spriteRenderer.sortingOrder;
            }

            if (weaponTransform != null)
            {
                weaponIdleLocalPos = weaponTransform.localPosition;
                weaponIdleLocalRot = weaponTransform.localRotation;
                weaponIdleLocalScale = weaponTransform.localScale;

                // Guard against zero scale from invalid prefab overrides or serialization issues
                if (weaponIdleLocalScale.sqrMagnitude < 0.001f || Mathf.Abs(weaponIdleLocalScale.x) < 0.001f)
                {
                    switch (weaponStyle)
                    {
                        case EnemyWeaponStyle.Shield:
                            weaponIdleLocalPos = new Vector3(0.42f, 0.02f, -0.08f);
                            weaponIdleLocalRot = Quaternion.identity;
                            weaponIdleLocalScale = new Vector3(0.24f, 1.38f, 1f);
                            break;
                        case EnemyWeaponStyle.Knife:
                            weaponIdleLocalPos = new Vector3(0.30f, -0.02f, -0.08f);
                            weaponIdleLocalRot = Quaternion.Euler(0f, 0f, 352f);
                            weaponIdleLocalScale = new Vector3(0.40f, 0.10f, 1f);
                            break;
                        case EnemyWeaponStyle.Baton:
                            weaponIdleLocalPos = new Vector3(-0.10f, 0.42f, -0.08f);
                            weaponIdleLocalRot = Quaternion.Euler(0f, 0f, 32f);
                            weaponIdleLocalScale = new Vector3(0.15f, 0.60f, 1f);
                            break;
                        case EnemyWeaponStyle.Pistol:
                            weaponIdleLocalPos = new Vector3(0.33f, 0.08f, -0.08f);
                            weaponIdleLocalRot = Quaternion.identity;
                            weaponIdleLocalScale = new Vector3(0.20f, 0.10f, 1f);
                            break;
                        case EnemyWeaponStyle.SMG:
                            weaponIdleLocalPos = new Vector3(0.35f, 0.08f, -0.08f);
                            weaponIdleLocalRot = Quaternion.identity;
                            weaponIdleLocalScale = new Vector3(1f, 1f, 1f);
                            break;
                    }
                    weaponTransform.localPosition = weaponIdleLocalPos;
                    weaponTransform.localRotation = weaponIdleLocalRot;
                    weaponTransform.localScale = weaponIdleLocalScale;
                }
            }

            if (stunBarRenderers != null)
            {
                for (int i = 0; i < stunBarRenderers.Length; i++)
                {
                    SetRendererColor(stunBarRenderers[i], StunRingYellow);
                }
            }
        }

        private void Update()
        {
            if (enemyBase == null || enemyBase.IsFloorSleeping) return;

            if (batonGuardBreakTimer > 0f)
            {
                batonGuardBreakTimer = Mathf.Max(0f, batonGuardBreakTimer - Time.deltaTime);
            }
            if (shieldBlockTimer > 0f)
            {
                shieldBlockTimer = Mathf.Max(0f, shieldBlockTimer - Time.deltaTime);
            }
            if (shieldRepelTimer > 0f)
            {
                shieldRepelTimer = Mathf.Max(0f, shieldRepelTimer - Time.deltaTime);
            }

            EnemyState state = enemyBase.CurrentState;
            UpdateSpriteAnimationState(state);

            if (state == EnemyState.Windup)
            {
                UpdateWindupFeedback();
            }
            else if (state == EnemyState.Groggy)
            {
                UpdateGroggyFeedback();
            }

            if (isAttackTweenActive)
            {
                UpdateAttackWeaponTween();
            }

            UpdateKnifeAttackSpriteAlignment(state);

            if (weaponStyle == EnemyWeaponStyle.Pistol && aimLaser != null)
            {
                UpdatePistolAimLaser(state);
            }

            UpdateOutfitHeadgear(state);

            if (visualRoot != null && spriteRenderer == null && state != EnemyState.Groggy && state != EnemyState.Dead)
            {
                float vx = enemyBase.LinearVelocityX;
                float targetAngle = Mathf.Abs(vx) > 0.1f ? -Mathf.Sign(vx) * Mathf.Clamp(Mathf.Abs(vx) * 1.3f, 1.5f, 5.5f) : 0f;
                visualRoot.localRotation = Quaternion.Lerp(visualRoot.localRotation, Quaternion.Euler(0f, 0f, targetAngle), Time.deltaTime * 14f);
            }
        }

        private void UpdateSpriteAnimationState(EnemyState state)
        {
            if (spriteAnimator == null || !spriteAnimator.isActiveAndEnabled) return;

            float vx = enemyBase != null ? enemyBase.LinearVelocityX : 0f;
            float vy = enemyBase != null ? enemyBase.LinearVelocityY : 0f;
            bool isMoving = enemyBase != null && (Mathf.Abs(vx) > 0.1f || enemyBase.IsClimbingStairs);
            bool isAirborne = enemyBase != null && !enemyBase.IsClimbingStairs && !enemyBase.IsUsingStairDoor &&
                              (!enemyBase.IsGrounded || enemyBase.IsJumping || enemyBase.IsDroppingThrough);

            // Prevent moonwalking: when actively moving in Patrol/Chase, ensure visual facing matches actual velocity X;
            // otherwise (Idle, Windup, Attack, etc.) always synchronize visual facing with enemyBase.FacingDirection.
            if ((state == EnemyState.Patrol || state == EnemyState.Chase) && Mathf.Abs(vx) > 0.15f)
            {
                ApplyFacingFlip(vx);
            }
            else if (enemyBase != null && state != EnemyState.Dead)
            {
                ApplyFacingFlip(enemyBase.FacingDirection);
            }

            int moveState = 0; // 0: Idle
            if (state == EnemyState.Dead && (weaponStyle == EnemyWeaponStyle.Knife || weaponStyle == EnemyWeaponStyle.Baton || weaponStyle == EnemyWeaponStyle.Pistol || weaponStyle == EnemyWeaponStyle.SMG || weaponStyle == EnemyWeaponStyle.Shield))
            {
                moveState = 8; // 8: Death
            }
            else if (state == EnemyState.Groggy)
            {
                moveState = 5; // 5: Groggy
            }
            else if (weaponStyle == EnemyWeaponStyle.Baton && batonGuardBreakTimer > 0f)
            {
                moveState = 9; // 9: Baton Vest/Guard Break
            }
            else if (state == EnemyState.Windup)
            {
                moveState = 3; // 3: Enemy_Knife_Windup
            }
            else if (state == EnemyState.Attack)
            {
                moveState = 4; // 4: Enemy_Knife_Attack
            }
            else if (weaponStyle == EnemyWeaponStyle.Shield && shieldRepelTimer > 0f)
            {
                moveState = 10; // 10: Shield Repel (Dodge Catch Shove)
            }
            else if (weaponStyle == EnemyWeaponStyle.Shield && shieldBlockTimer > 0f)
            {
                moveState = 9; // 9: Shield Block (Frontal Attack Deflected)
            }
            else if (isAirborne && state != EnemyState.Dead)
            {
                if ((enemyBase.IsJumping && vy > -0.5f) || vy > 0.8f)
                {
                    moveState = 6; // 6: Enemy_Knife_Jump
                }
                else if (enemyBase.IsDroppingThrough || vy <= -0.5f)
                {
                    moveState = 7; // 7: Enemy_Knife_Fall
                }
                else if (state == EnemyState.Chase && isMoving)
                {
                    moveState = 2; // Keep Run on tiny 1-tick floor seam
                }
            }
            else if (state == EnemyState.Chase && isMoving)
            {
                moveState = 2; // 2: Enemy_Knife_Run
            }
            else if (state == EnemyState.Patrol && isMoving)
            {
                moveState = 1; // 1: Enemy_Knife_Walk
            }

            if (moveState != lastAppliedMoveState)
            {
                lastAppliedMoveState = moveState;
                spriteAnimator.SetInteger(MoveStateHash, moveState);
            }
        }

        private bool IsPlayingKnifeAttackSequence()
        {
            if (weaponStyle != EnemyWeaponStyle.Knife || spriteAnimator == null || !spriteAnimator.isActiveAndEnabled)
                return false;

            var current = spriteAnimator.GetCurrentAnimatorStateInfo(0);
            if (current.shortNameHash == WindupStateHash || current.shortNameHash == AttackStateHash)
                return true;

            if (spriteAnimator.IsInTransition(0))
            {
                int nextHash = spriteAnimator.GetNextAnimatorStateInfo(0).shortNameHash;
                if (nextHash == WindupStateHash || nextHash == AttackStateHash)
                    return true;
            }

            return false;
        }

        private void UpdateKnifeAttackSpriteAlignment(EnemyState state)
        {
            if (spriteRenderer == null || weaponStyle != EnemyWeaponStyle.Knife) return;

            if (state == EnemyState.Windup || state == EnemyState.Groggy)
            {
                spriteRenderer.transform.localPosition = spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f);
                return;
            }

            if (state == EnemyState.Attack || IsPlayingKnifeAttackSequence())
            {
                if (!isAttackTweenActive)
                {
                    spriteRenderer.transform.localPosition = spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f);
                }
                return;
            }

            spriteRenderer.transform.localPosition = spriteIdleLocalPos;
        }

        private void HandleStateChanged(EnemyState newState)
        {
            if (deathRoutine != null && newState != EnemyState.Dead)
            {
                StopCoroutine(deathRoutine);
                deathRoutine = null;
            }

            lastAppliedMoveState = -1;
            UpdateSpriteAnimationState(newState);

            switch (newState)
            {
                case EnemyState.Idle:
                case EnemyState.Patrol:
                case EnemyState.Chase:
                    if (guardFlashRoutine != null)
                    {
                        StopCoroutine(guardFlashRoutine);
                        guardFlashRoutine = null;
                    }
                    hasArmor = weaponStyle != EnemyWeaponStyle.Baton || hasArmor;
                    isAttackTweenActive = false;
                    ApplyIdleVisuals();
                    break;

                case EnemyState.Windup:
                    isAttackTweenActive = false;
                    if (spriteAnimator != null && spriteAnimator.isActiveAndEnabled)
                        spriteAnimator.ResetTrigger(CancelAttackHash);
                    EnsureVisualVisible();
                    SetStunIndicatorActive(false);
                    ResetVisualRootWobble();
                    SetRendererColor(bodyRenderer, GetCurrentBodyColor());
                    ApplyWindupAnticipationPose();
                    break;

                case EnemyState.Attack:
                    if (spriteAnimator != null && spriteAnimator.isActiveAndEnabled)
                        spriteAnimator.ResetTrigger(CancelAttackHash);
                    EnsureVisualVisible();
                    SetStunIndicatorActive(false);
                    ResetVisualRootWobble();
                    SetRendererColor(bodyRenderer, GetCurrentBodyColor());
                    SetRendererColor(visorRenderer, visorBaseColor);
                    SetRendererColor(weaponRenderer, Color.white);
                    if (spriteRenderer != null) spriteRenderer.color = Color.white;
                    attackTweenTimer = 0f;
                    isAttackTweenActive = true;
                    break;

                case EnemyState.Groggy:
                    isAttackTweenActive = false;
                    shieldBlockTimer = 0f;
                    shieldRepelTimer = 0f;
                    EnsureVisualVisible();
                    RestoreWeaponRestingPose();
                    SetRendererColor(bodyRenderer, GroggyGrayBody);
                    SetRendererColor(visorRenderer, GroggyGraySub);
                    SetRendererColor(weaponRenderer, GroggyGraySub);
                    if (spriteRenderer != null)
                    {
                        spriteRenderer.color = new Color(0.76f, 0.76f, 0.86f, 1f);
                        if (weaponStyle == EnemyWeaponStyle.Knife)
                        {
                            spriteRenderer.transform.localPosition = spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f);
                        }
                        else
                        {
                            spriteRenderer.transform.localPosition = spriteIdleLocalPos;
                        }
                    }
                    SetStunIndicatorActive(true);
                    break;

                case EnemyState.Dead:
                    isAttackTweenActive = false;
                    batonGuardBreakTimer = 0f;
                    shieldBlockTimer = 0f;
                    shieldRepelTimer = 0f;
                    if (spriteAnimator != null && spriteAnimator.isActiveAndEnabled)
                    {
                        if (weaponStyle == EnemyWeaponStyle.Knife || weaponStyle == EnemyWeaponStyle.Baton || weaponStyle == EnemyWeaponStyle.Pistol || weaponStyle == EnemyWeaponStyle.SMG || weaponStyle == EnemyWeaponStyle.Shield)
                        {
                            spriteAnimator.ResetTrigger(CancelAttackHash);
                            string deathStateName = weaponStyle == EnemyWeaponStyle.Baton
                                ? "Enemy_Baton_Death"
                                : (weaponStyle == EnemyWeaponStyle.Pistol
                                    ? "Enemy_Pistol_Death"
                                    : (weaponStyle == EnemyWeaponStyle.SMG
                                        ? "Enemy_SMG_Death"
                                        : (weaponStyle == EnemyWeaponStyle.Shield ? "Enemy_Shield_Death" : "Enemy_Knife_Death")));
                            spriteAnimator.Play(deathStateName, 0, 0f);
                        }
                        else
                        {
                            spriteAnimator.SetTrigger(CancelAttackHash);
                        }
                    }
                    SetStunIndicatorActive(false);
                    ResetVisualRootWobble();
                    if (spriteRenderer != null) spriteRenderer.transform.localPosition = spriteIdleLocalPos;
                    if (aimLaser != null) aimLaser.enabled = false;
                    if (deathRoutine != null) StopCoroutine(deathRoutine);
                    deathRoutine = StartCoroutine(DeathFlashRoutine());
                    break;
            }
        }

        private void HandleArmorStateChanged(bool armorActive)
        {
            bool brokeJustNow = hasArmor && !armorActive;
            hasArmor = armorActive;
            ApplyBatonWoundVisualState();

            if (brokeJustNow && isActiveAndEnabled && enemyBase.CurrentState != EnemyState.Dead)
            {
                if (weaponStyle == EnemyWeaponStyle.Baton)
                {
                    batonGuardBreakTimer = 0.24f;
                    UpdateSpriteAnimationState(enemyBase.CurrentState);
                }
                if (guardFlashRoutine != null) StopCoroutine(guardFlashRoutine);
                guardFlashRoutine = StartCoroutine(GuardImpactFlashRoutine());
            }
            else if (enemyBase != null && enemyBase.CurrentState == EnemyState.Idle)
            {
                SetRendererColor(bodyRenderer, GetCurrentBodyColor());
            }
        }

        public void TriggerGuardBlockFlash()
        {
            if (!isActiveAndEnabled || (enemyBase != null && enemyBase.CurrentState == EnemyState.Dead)) return;

            if (weaponStyle == EnemyWeaponStyle.Shield && enemyBase != null &&
                enemyBase.CurrentState != EnemyState.Groggy &&
                enemyBase.CurrentState != EnemyState.Windup &&
                enemyBase.CurrentState != EnemyState.Attack)
            {
                shieldBlockTimer = 0.24f;
                UpdateSpriteAnimationState(enemyBase.CurrentState);
                if (spriteAnimator != null && spriteAnimator.isActiveAndEnabled)
                {
                    spriteAnimator.Play("Enemy_Shield_Block", 0, 0f);
                }
            }

            if (guardFlashRoutine != null) StopCoroutine(guardFlashRoutine);
            guardFlashRoutine = StartCoroutine(GuardImpactFlashRoutine());
        }

        public void TriggerShieldRepel()
        {
            if (!isActiveAndEnabled || (enemyBase != null && enemyBase.CurrentState == EnemyState.Dead)) return;

            if (weaponStyle == EnemyWeaponStyle.Shield && enemyBase != null &&
                enemyBase.CurrentState != EnemyState.Groggy &&
                enemyBase.CurrentState != EnemyState.Windup &&
                enemyBase.CurrentState != EnemyState.Attack)
            {
                shieldRepelTimer = 0.28f;
                shieldBlockTimer = 0f;
                UpdateSpriteAnimationState(enemyBase.CurrentState);
                if (spriteAnimator != null && spriteAnimator.isActiveAndEnabled)
                {
                    spriteAnimator.Play("Enemy_Shield_Repel", 0, 0f);
                }
            }

            if (guardFlashRoutine != null) StopCoroutine(guardFlashRoutine);
            guardFlashRoutine = StartCoroutine(GuardImpactFlashRoutine());
        }

        private IEnumerator GuardImpactFlashRoutine()
        {
            SetRendererColor(bodyRenderer, Color.white);
            SetRendererColor(weaponRenderer, Color.white);
            if (spriteRenderer != null) spriteRenderer.color = Color.white;
            yield return CROW.Combat.WaitCache.ForSeconds(0.11f);

            if (enemyBase != null && enemyBase.CurrentState != EnemyState.Groggy && enemyBase.CurrentState != EnemyState.Dead)
            {
                SetRendererColor(bodyRenderer, GetCurrentBodyColor());
                SetRendererColor(weaponRenderer, weaponBaseColor);
                if (spriteRenderer != null) spriteRenderer.color = Color.white;
            }
            guardFlashRoutine = null;
        }

        private void ApplyFacingFlip(float facingDir)
        {
            if (visualRoot == null) return;
            float sign = facingDir >= 0f ? 1f : -1f;
            visualRoot.localScale = new Vector3(
                visualRootIdleScale.x * sign,
                visualRootIdleScale.y,
                visualRootIdleScale.z
            );
        }

        public void ResetVisualState()
        {
            if (deathRoutine != null)
            {
                StopCoroutine(deathRoutine);
                deathRoutine = null;
            }

            if (guardFlashRoutine != null)
            {
                StopCoroutine(guardFlashRoutine);
                guardFlashRoutine = null;
            }

            isAttackTweenActive = false;
            batonGuardBreakTimer = 0f;
            shieldBlockTimer = 0f;
            shieldRepelTimer = 0f;
            hasArmor = true;
            lastAppliedMoveState = -1;
            if (spriteAnimator != null && spriteAnimator.isActiveAndEnabled)
            {
                spriteAnimator.ResetTrigger(CancelAttackHash);
            }
            EnsureVisualVisible();
            ApplyIdleVisuals();
            if (enemyBase != null)
            {
                ApplyOutfitVariant(enemyBase.OutfitVariant);
            }
            ApplyBatonWoundVisualState();
            ApplyFacingFlip(enemyBase != null ? enemyBase.FacingDirection : -1f);
            if (enemyBase != null) UpdateSpriteAnimationState(enemyBase.CurrentState);
        }

        private static Material GetSharedOutfitMaterial()
        {
            if (s_SharedOutfitMaterial != null) return s_SharedOutfitMaterial;

            Material template = Resources.Load<Material>("Materials/M_EnemyOutfitSwap");
            if (template != null)
            {
                s_SharedOutfitMaterial = new Material(template) { name = "M_EnemyOutfitSwap_Runtime" };
                return s_SharedOutfitMaterial;
            }

            Shader sh = Shader.Find("Crow/2D/Sprite-Lit-EnemyOutfit");
            if (sh != null)
            {
                s_SharedOutfitMaterial = new Material(sh) { name = "M_EnemyOutfitSwap_Runtime" };
            }
            return s_SharedOutfitMaterial;
        }

        private void ApplyBatonWoundVisualState()
        {
            if (spriteRenderer == null) return;

            bool showWound = (weaponStyle == EnemyWeaponStyle.Baton) && !hasArmor;
            if (showWound)
            {
                Material outfitMat = GetSharedOutfitMaterial();
                if (outfitMat != null && spriteRenderer.sharedMaterial != outfitMat)
                {
                    spriteRenderer.sharedMaterial = outfitMat;
                }
            }

            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            spriteRenderer.GetPropertyBlock(propBlock);
            propBlock.SetFloat(WoundLevelProp, showWound ? 1f : 0f);
            spriteRenderer.SetPropertyBlock(propBlock);
        }

        public void ApplyOutfitVariant(EnemyOutfitVariant variant)
        {
            activeOutfitVariant = variant;
            headgearDetached = false;
            headgearDetachedAngle = 0f;

            // Only apply outfit swap to the 3 base enemy archetypes (Knife, Baton, Pistol)
            bool isBaseThree = (weaponStyle == EnemyWeaponStyle.Knife ||
                                weaponStyle == EnemyWeaponStyle.Baton ||
                                weaponStyle == EnemyWeaponStyle.Pistol);

            if (spriteRenderer == null)
            {
                AutoBindReferences();
            }

            if (spriteRenderer != null && isBaseThree)
            {
                if (variant != EnemyOutfitVariant.DefaultSlum || weaponStyle == EnemyWeaponStyle.Baton)
                {
                    Material outfitMat = GetSharedOutfitMaterial();
                    if (outfitMat != null)
                    {
                        spriteRenderer.sharedMaterial = outfitMat;
                    }
                }

                if (propBlock == null) propBlock = new MaterialPropertyBlock();
                spriteRenderer.GetPropertyBlock(propBlock);
                propBlock.SetFloat(OutfitModeProp, (float)variant);
                propBlock.SetFloat(WoundLevelProp, (weaponStyle == EnemyWeaponStyle.Baton && !hasArmor) ? 1f : 0f);
                spriteRenderer.SetPropertyBlock(propBlock);

                EnsureHeadgearRenderer();
                if (headgearRenderer != null)
                {
                    if (variant == EnemyOutfitVariant.FactoryWorkwear)
                    {
                        headgearRenderer.sprite = GetOrCreateHeadgearSprite(true);
                        headgearRenderer.gameObject.SetActive(true);
                        headgearRenderer.transform.localRotation = Quaternion.identity;
                    }
                    else if (variant == EnemyOutfitVariant.MilitaryUniform)
                    {
                        headgearRenderer.sprite = GetOrCreateHeadgearSprite(false);
                        headgearRenderer.gameObject.SetActive(true);
                        headgearRenderer.transform.localRotation = Quaternion.identity;
                    }
                    else
                    {
                        headgearRenderer.gameObject.SetActive(false);
                    }
                }
            }
            else if (headgearRenderer != null)
            {
                headgearRenderer.gameObject.SetActive(false);
            }
        }

        private void EnsureHeadgearRenderer()
        {
            if (headgearRenderer != null || spriteRenderer == null) return;

            Transform existing = spriteRenderer.transform.Find("OutfitHeadgear");
            GameObject hgObj = existing != null ? existing.gameObject : new GameObject("OutfitHeadgear");
            if (hgObj.transform.parent != spriteRenderer.transform)
            {
                hgObj.transform.SetParent(spriteRenderer.transform, false);
            }
            hgObj.transform.localScale = Vector3.one;
            headgearRenderer = hgObj.GetComponent<SpriteRenderer>();
            if (headgearRenderer == null)
            {
                headgearRenderer = hgObj.AddComponent<SpriteRenderer>();
            }
            headgearRenderer.sortingLayerID = spriteRenderer.sortingLayerID;
            headgearRenderer.sortingOrder = spriteIdleSortingOrder + 2;
        }

        private void UpdateOutfitHeadgear(EnemyState state)
        {
            if (enemyBase != null && enemyBase.OutfitVariant != activeOutfitVariant)
            {
                ApplyOutfitVariant(enemyBase.OutfitVariant);
            }

            if (headgearRenderer == null || !headgearRenderer.gameObject.activeSelf || spriteRenderer == null) return;

            headgearRenderer.enabled = spriteRenderer.enabled;
            headgearRenderer.sortingOrder = spriteRenderer.sortingOrder + 2;

            if (state == EnemyState.Dead)
            {
                if (!headgearDetached)
                {
                    headgearDetached = true;
                    headgearDetachedLocalPos = headgearRenderer.transform.localPosition;
                    headgearDetachedVel = new Vector2(-0.85f, 2.6f);
                    headgearDetachedAngle = 0f;
                }

                float dt = Time.deltaTime;
                headgearDetachedVel.y -= 9.8f * dt;
                headgearDetachedLocalPos += (Vector3)(headgearDetachedVel * dt);
                float floorLocalY = 0.08f;
                if (headgearDetachedLocalPos.y < floorLocalY)
                {
                    headgearDetachedLocalPos.y = floorLocalY;
                    headgearDetachedVel = Vector2.zero;
                }
                else
                {
                    headgearDetachedAngle += 420f * dt;
                }

                headgearRenderer.transform.localPosition = headgearDetachedLocalPos;
                headgearRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, headgearDetachedAngle);
                return;
            }

            if (headgearDetached)
            {
                headgearDetached = false;
                headgearRenderer.transform.localRotation = Quaternion.identity;
            }

            float headY = 1.18f;
            if (spriteRenderer.sprite != null)
            {
                Bounds b = spriteRenderer.sprite.bounds;
                headY = b.max.y - 0.16f;
            }

            float bobY = 0f;
            float offsetX = 0.01f;
            if (enemyBase != null && enemyBase.IsWorkingIdle)
            {
                headgearWorkBobPhase += Time.deltaTime * 5.5f;
                bobY = Mathf.Sin(headgearWorkBobPhase) * 0.025f;
                offsetX = 0.03f;
                if (visualRoot != null)
                {
                    float workTilt = Mathf.Sin(headgearWorkBobPhase) * 3.2f;
                    visualRoot.localRotation = Quaternion.Euler(0f, 0f, -workTilt);
                }
            }
            else if (enemyBase != null && Mathf.Abs(enemyBase.LinearVelocityX) > 0.2f)
            {
                bobY = Mathf.Abs(Mathf.Sin(Time.time * 14f)) * 0.025f;
            }

            headgearRenderer.transform.localPosition = new Vector3(offsetX, headY + bobY, -0.02f);
        }

        private static Sprite GetOrCreateHeadgearSprite(bool isHardHat)
        {
            if (isHardHat && s_HardHatSprite != null) return s_HardHatSprite;
            if (!isHardHat && s_MilitaryHelmetSprite != null) return s_MilitaryHelmetSprite;

            const int w = 16;
            const int h = 10;
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                name = isHardHat ? "Tex_HardHat_16x10" : "Tex_MilitaryHelmet_16x10"
            };

            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 outline = new Color32(20, 18, 22, 255);
            Color32 mainDark = isHardHat ? new Color32(204, 142, 18, 255) : new Color32(42, 54, 38, 255);
            Color32 mainMid = isHardHat ? new Color32(245, 192, 34, 255) : new Color32(64, 80, 56, 255);
            Color32 mainBright = isHardHat ? new Color32(255, 232, 96, 255) : new Color32(92, 110, 80, 255);
            Color32 bandCol = isHardHat ? new Color32(235, 95, 24, 255) : new Color32(30, 34, 32, 255);
            Color32 goggleCol = isHardHat ? new Color32(250, 245, 210, 255) : new Color32(185, 48, 44, 255);

            Color32[] pixels = new Color32[w * h];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 2; x < w - 2; x++)
                {
                    // Dome shape
                    int dx = Mathf.Abs(x - 7);
                    if (y == 1)
                    {
                        // Brim (extends slightly right for front visor bill)
                        if (x >= 2 && x <= 14)
                        {
                            pixels[y * w + x] = (x == 2 || x == 14) ? outline : bandCol;
                        }
                    }
                    else if (y <= 7)
                    {
                        int maxDx = 6 - (y - 2) / 2;
                        if (dx <= maxDx)
                        {
                            if (dx == maxDx || (y == 7 && dx <= maxDx))
                            {
                                pixels[y * w + x] = outline;
                            }
                            else if (y == 2)
                            {
                                pixels[y * w + x] = (x >= 9 && x <= 11) ? goggleCol : bandCol;
                            }
                            else if (y >= 5 && x <= 7)
                            {
                                pixels[y * w + x] = mainBright;
                            }
                            else if (x >= 9)
                            {
                                pixels[y * w + x] = mainDark;
                            }
                            else
                            {
                                pixels[y * w + x] = mainMid;
                            }
                        }
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            Sprite sp = Sprite.Create(tex, new Rect(0, 0, w, h), new Vector2(0.5f, 0.2f), 32f);
            sp.name = tex.name;
            if (isHardHat) s_HardHatSprite = sp;
            else s_MilitaryHelmetSprite = sp;
            return sp;
        }

        private void ApplyIdleVisuals()
        {
            EnsureVisualVisible();
            ResetVisualRootWobble();
            RestoreWeaponRestingPose();
            SetStunIndicatorActive(false);

            SetRendererColor(bodyRenderer, GetCurrentBodyColor());
            SetRendererColor(visorRenderer, visorBaseColor);
            SetRendererColor(weaponRenderer, weaponBaseColor);
            if (spriteRenderer != null)
            {
                spriteRenderer.color = Color.white;
                spriteRenderer.sortingOrder = spriteIdleSortingOrder;
                if (!IsPlayingKnifeAttackSequence())
                {
                    spriteRenderer.transform.localPosition = spriteIdleLocalPos;
                }
            }
            ApplyBatonWoundVisualState();
        }

        private void UpdateWindupFeedback()
        {
            bool whitePhase = Mathf.PingPong(Time.time * windupBlinkSpeed, 1f) > 0.5f;
            Color blinkColor = whitePhase ? Color.white : WindupYellow;

            SetRendererColor(visorRenderer, blinkColor);
            SetRendererColor(weaponRenderer, blinkColor);
            if (spriteRenderer != null)
            {
                spriteRenderer.color = blinkColor;
            }
        }

        private void ApplyWindupAnticipationPose()
        {
            if (spriteRenderer != null && weaponStyle == EnemyWeaponStyle.Knife)
            {
                spriteRenderer.transform.localPosition = spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f);
            }

            if (weaponTransform == null) return;

            switch (weaponStyle)
            {
                case EnemyWeaponStyle.Knife:
                    // 단검을 뒤로 살짝 당겨 찌르기 준비
                    weaponTransform.localPosition = weaponIdleLocalPos + new Vector3(-0.12f, -0.02f, 0f);
                    weaponTransform.localRotation = Quaternion.Euler(0f, 0f, 12f);
                    weaponTransform.localScale = weaponIdleLocalScale;
                    break;

                case EnemyWeaponStyle.Baton:
                    // 어깨 위의 진압봉을 머리 위 높이 치켜듦
                    weaponTransform.localPosition = weaponIdleLocalPos + new Vector3(-0.06f, 0.16f, 0f);
                    weaponTransform.localRotation = Quaternion.Euler(0f, 0f, 55f);
                    weaponTransform.localScale = weaponIdleLocalScale;
                    break;

                case EnemyWeaponStyle.Pistol:
                    weaponTransform.localPosition = weaponIdleLocalPos;
                    weaponTransform.localScale = weaponIdleLocalScale;
                    break;

                case EnemyWeaponStyle.SMG:
                    weaponTransform.localPosition = weaponIdleLocalPos + new Vector3(-0.06f, 0.02f, 0f);
                    weaponTransform.localRotation = Quaternion.Euler(0f, 0f, 8f);
                    weaponTransform.localScale = weaponIdleLocalScale;
                    break;

                case EnemyWeaponStyle.Shield:
                    // 방패를 뒤로 살짝 뺐다가 밀치기 돌진 준비
                    weaponTransform.localPosition = weaponIdleLocalPos + new Vector3(-0.14f, 0.01f, 0f);
                    weaponTransform.localRotation = Quaternion.Euler(0f, 0f, 6f);
                    weaponTransform.localScale = weaponIdleLocalScale;
                    break;
            }
        }

        private void UpdateAttackWeaponTween()
        {
            if (weaponTransform == null && spriteRenderer == null)
            {
                isAttackTweenActive = false;
                return;
            }

            attackTweenTimer += Time.deltaTime;
            float normalized = Mathf.Clamp01(attackTweenTimer / Mathf.Max(0.05f, attackTweenDuration));

            // 전반 30% 구간 급격한 타격 돌출 -> 후반 70% 구간 복귀
            float punch = normalized < 0.3f
                ? normalized / 0.3f
                : 1f - ((normalized - 0.3f) / 0.7f);
            punch = Mathf.Clamp01(punch);

            if (spriteRenderer != null && weaponStyle == EnemyWeaponStyle.Knife)
            {
                spriteRenderer.transform.localPosition = Vector3.Lerp(
                    spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f),
                    spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX + 0.06f, 0f, 0f),
                    punch
                );
            }

            if (weaponTransform == null)
            {
                if (normalized >= 1f)
                {
                    isAttackTweenActive = false;
                    if (spriteRenderer != null)
                    {
                        spriteRenderer.transform.localPosition = IsPlayingKnifeAttackSequence()
                            ? spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f)
                            : spriteIdleLocalPos;
                    }
                }
                return;
            }

            switch (weaponStyle)
            {
                case EnemyWeaponStyle.Knife:
                    weaponTransform.localPosition = Vector3.Lerp(
                        weaponIdleLocalPos,
                        weaponIdleLocalPos + new Vector3(0.36f, 0.02f, 0f),
                        punch
                    );
                    weaponTransform.localRotation = Quaternion.Slerp(
                        weaponIdleLocalRot,
                        Quaternion.Euler(0f, 0f, 0f),
                        punch
                    );
                    weaponTransform.localScale = Vector3.Lerp(
                        weaponIdleLocalScale,
                        new Vector3(weaponIdleLocalScale.x * 1.55f, weaponIdleLocalScale.y * 0.8f, 1f),
                        punch
                    );
                    break;

                case EnemyWeaponStyle.Baton:
                    weaponTransform.localPosition = Vector3.Lerp(
                        weaponIdleLocalPos,
                        new Vector3(0.42f, 0.02f, weaponIdleLocalPos.z),
                        punch
                    );
                    weaponTransform.localRotation = Quaternion.Slerp(
                        weaponIdleLocalRot,
                        Quaternion.Euler(0f, 0f, -78f),
                        punch
                    );
                    weaponTransform.localScale = Vector3.Lerp(
                        weaponIdleLocalScale,
                        new Vector3(weaponIdleLocalScale.x * 1.2f, weaponIdleLocalScale.y * 1.35f, 1f),
                        punch
                    );
                    break;

                case EnemyWeaponStyle.Pistol:
                    weaponTransform.localPosition = Vector3.Lerp(
                        weaponIdleLocalPos,
                        weaponIdleLocalPos + new Vector3(-0.12f, 0.05f, 0f),
                        punch
                    );
                    weaponTransform.localRotation = Quaternion.Slerp(
                        weaponIdleLocalRot,
                        Quaternion.Euler(0f, 0f, 22f),
                        punch
                    );
                    weaponTransform.localScale = Vector3.Lerp(
                        weaponIdleLocalScale,
                        new Vector3(weaponIdleLocalScale.x * 1.25f, weaponIdleLocalScale.y * 1.3f, 1f),
                        punch
                    );
                    break;

                case EnemyWeaponStyle.SMG:
                    weaponTransform.localPosition = Vector3.Lerp(
                        weaponIdleLocalPos,
                        weaponIdleLocalPos + new Vector3(-0.14f, 0.03f, 0f),
                        punch
                    );
                    weaponTransform.localRotation = Quaternion.Slerp(
                        weaponIdleLocalRot,
                        Quaternion.Euler(0f, 0f, 16f),
                        punch
                    );
                    weaponTransform.localScale = Vector3.Lerp(
                        weaponIdleLocalScale,
                        new Vector3(weaponIdleLocalScale.x * 1.15f, weaponIdleLocalScale.y * 1.25f, 1f),
                        punch
                    );
                    break;

                case EnemyWeaponStyle.Shield:
                    weaponTransform.localPosition = Vector3.Lerp(
                        weaponIdleLocalPos,
                        weaponIdleLocalPos + new Vector3(0.32f, 0.02f, 0f),
                        punch
                    );
                    weaponTransform.localRotation = Quaternion.Slerp(
                        weaponIdleLocalRot,
                        Quaternion.Euler(0f, 0f, -6f),
                        punch
                    );
                    weaponTransform.localScale = Vector3.Lerp(
                        weaponIdleLocalScale,
                        new Vector3(weaponIdleLocalScale.x * 1.25f, weaponIdleLocalScale.y * 1.08f, 1f),
                        punch
                    );
                    break;
            }

            SetRendererColor(weaponRenderer, Color.Lerp(weaponBaseColor, Color.white, punch));

            if (normalized >= 1f)
            {
                isAttackTweenActive = false;
                if (spriteRenderer != null)
                {
                    spriteRenderer.transform.localPosition = IsPlayingKnifeAttackSequence()
                        ? spriteIdleLocalPos + new Vector3(KnifeAttackSpriteAlignOffsetX, 0f, 0f)
                        : spriteIdleLocalPos;
                }
                if (enemyBase != null && enemyBase.CurrentState == EnemyState.Idle)
                {
                    RestoreWeaponRestingPose();
                    SetRendererColor(weaponRenderer, weaponBaseColor);
                }
            }
        }

        private void UpdateGroggyFeedback()
        {
            if (visualRoot != null && spriteRenderer == null)
            {
                float angle = Mathf.Sin(Time.time * groggyWobbleFrequency) * groggyWobbleAngle;
                visualRoot.localRotation = Quaternion.Euler(0f, 0f, angle);
            }

            if (groggyBar != null && enemyBase != null)
            {
                groggyBar.SetVisible(true);
                groggyBar.SetNormalizedValue(enemyBase.GroggyNormalizedRemaining);
            }
        }

        private void UpdatePistolAimLaser(EnemyState state)
        {
            if (aimLaser == null) return;

            if (!Application.isPlaying || enemyBase == null || enemyBase.IsDead ||
                visualRoot == null || !visualRoot.gameObject.activeSelf ||
                state != EnemyState.Windup)
            {
                aimLaser.enabled = false;
                return;
            }

            Vector2 origin = weaponTransform != null
                ? (Vector2)weaponTransform.position
                : (Vector2)transform.position + new Vector2(enemyBase.FacingDirection * 0.4f, 0.75f);

            Vector2 aimDir = new Vector2(enemyBase.FacingDirection, 0f);
            if (enemyBase.PlayerTransform != null)
            {
                Vector2 targetPos = (Vector2)enemyBase.PlayerTransform.position + Vector2.up * 0.7f;
                Vector2 raw = targetPos - origin;
                if (raw.sqrMagnitude > 0.001f)
                {
                    aimDir = raw.normalized;
                }
            }

            // 사격 준비 중 총신 방향을 조준 각도에 맞춤
            if (!isAttackTweenActive && weaponTransform != null)
            {
                float signedLocalX = Mathf.Abs(aimDir.x);
                float localAngle = Mathf.Clamp(Mathf.Atan2(aimDir.y, Mathf.Max(0.1f, signedLocalX)) * Mathf.Rad2Deg, -45f, 45f);
                weaponTransform.localRotation = Quaternion.Euler(0f, 0f, localAngle);
            }

            aimLaser.enabled = true;
            aimLaser.useWorldSpace = true;
            aimLaser.sortingLayerName = "Default";
            aimLaser.sortingOrder = 35;
            aimLaser.positionCount = 2;

            Vector2 endPoint = origin + aimDir * laserMaxDistance;
            if (groundLayerMask != 0)
            {
                RaycastHit2D hit = default;
                int laserHitCount = Physics2D.RaycastNonAlloc(origin, aimDir, s_LaserHits, laserMaxDistance, groundLayerMask);
                float nearestLaserDist = float.MaxValue;
                for (int i = 0; i < laserHitCount; i++)
                {
                    var candidate = s_LaserHits[i];
                    if (candidate.collider == null || candidate.collider.isTrigger || candidate.collider.usedByEffector) continue;
                    if (candidate.distance < nearestLaserDist)
                    {
                        nearestLaserDist = candidate.distance;
                        hit = candidate;
                    }
                }
                if (hit.collider != null)
                {
                    endPoint = hit.point;
                }
            }

            aimLaser.SetPosition(0, new Vector3(origin.x, origin.y, -0.15f));
            aimLaser.SetPosition(1, new Vector3(endPoint.x, endPoint.y, -0.15f));

            bool whitePhase = Mathf.PingPong(Time.time * windupBlinkSpeed, 1f) > 0.5f;
            Color laserCol = whitePhase ? Color.white : WindupYellow;
            aimLaser.startWidth = 0.055f;
            aimLaser.endWidth = 0.055f;
            aimLaser.startColor = laserCol;
            aimLaser.endColor = laserCol;
        }

        private IEnumerator DeathFlashRoutine()
        {
            EnsureVisualVisible();
            SetRendererColor(bodyRenderer, DeathCrimson);
            SetRendererColor(visorRenderer, Color.white);
            SetRendererColor(weaponRenderer, DeathCrimson);

            bool hasDeathSprite = (weaponStyle == EnemyWeaponStyle.Knife || weaponStyle == EnemyWeaponStyle.Baton || weaponStyle == EnemyWeaponStyle.Pistol || weaponStyle == EnemyWeaponStyle.SMG || weaponStyle == EnemyWeaponStyle.Shield) && spriteAnimator != null && spriteRenderer != null;
            if (spriteRenderer != null) spriteRenderer.color = DeathCrimson;

            if (visualRoot != null)
            {
                float sign = enemyBase != null && enemyBase.FacingDirection >= 0f ? 1f : -1f;
                if (hasDeathSprite)
                {
                    visualRoot.localScale = new Vector3(visualRootIdleScale.x * sign, visualRootIdleScale.y, visualRootIdleScale.z);
                }
                else
                {
                    visualRoot.localScale = new Vector3(visualRootIdleScale.x * 1.1f * sign, visualRootIdleScale.y * 0.9f, visualRootIdleScale.z);
                }
            }

            if (hasDeathSprite)
            {
                // Brief crimson hit-flash on F1 HitImpact, then play full 6-frame collapse and leave corpse lying on ground.
                float flashTime = Mathf.Min(0.08f, deathFlashDuration);
                yield return CROW.Combat.WaitCache.ForSeconds(flashTime);
                if (spriteRenderer != null && enemyBase != null && enemyBase.CurrentState == EnemyState.Dead)
                {
                    spriteRenderer.color = Color.white;
                    spriteRenderer.sortingOrder = spriteIdleSortingOrder - 1;
                }

                float clipRemaining = Mathf.Max(0.1f, 0.50f - flashTime);
                yield return CROW.Combat.WaitCache.ForSeconds(clipRemaining);

                if (enemyBase == null || enemyBase.CurrentState == EnemyState.Dead)
                {
                    EnsureVisualVisible();
                    OnDeathVisualCompleted?.Invoke(transform.position + Vector3.up * 0.25f);
                }

                deathRoutine = null;
                yield break;
            }

            // Modular humanoid fallback (Baton / Pistol / Shield): brief crimson flash, then collapse backward onto ground & remain as corpse.
            float modularFlash = Mathf.Min(0.08f, deathFlashDuration);
            yield return CROW.Combat.WaitCache.ForSeconds(modularFlash);

            if (enemyBase == null || enemyBase.CurrentState == EnemyState.Dead)
            {
                SetRendererColor(bodyRenderer, bodyBaseColor * 0.72f);
                SetRendererColor(visorRenderer, GroggyGraySub);
                SetRendererColor(weaponRenderer, weaponBaseColor * 0.75f);

                if (visualRoot != null)
                {
                    float impactDir = enemyBase != null ? enemyBase.LastDeathImpactDirX : -1f;
                    float fallZDeg = impactDir >= 0f ? 86f : -86f;
                    Quaternion startRot = visualRoot.localRotation;
                    Quaternion endRot = Quaternion.Euler(0f, 0f, fallZDeg);
                    Vector3 startPos = visualRootIdleLocalPos;
                    Vector3 endPos = visualRootIdleLocalPos + new Vector3(0f, -0.44f, 0.03f);
                    float sign = enemyBase != null && enemyBase.FacingDirection >= 0f ? 1f : -1f;
                    visualRoot.localScale = new Vector3(visualRootIdleScale.x * sign, visualRootIdleScale.y, visualRootIdleScale.z);

                    const float collapseDur = 0.24f;
                    float tElapsed = 0f;
                    while (tElapsed < collapseDur && (enemyBase == null || enemyBase.CurrentState == EnemyState.Dead))
                    {
                        tElapsed += Time.deltaTime;
                        float t = Mathf.Clamp01(tElapsed / collapseDur);
                        float ease = t * t;
                        visualRoot.localRotation = Quaternion.Slerp(startRot, endRot, ease);
                        visualRoot.localPosition = Vector3.Lerp(startPos, endPos, ease);
                        yield return null;
                    }

                    if (enemyBase == null || enemyBase.CurrentState == EnemyState.Dead)
                    {
                        visualRoot.localRotation = endRot;
                        visualRoot.localPosition = endPos;
                    }
                }

                EnsureVisualVisible();
                OnDeathVisualCompleted?.Invoke(transform.position + Vector3.up * 0.25f);
            }

            deathRoutine = null;
        }

        private void EnsureVisualVisible()
        {
            if (visualRoot != null && !visualRoot.gameObject.activeSelf)
            {
                visualRoot.gameObject.SetActive(true);
            }
        }

        private void ResetVisualRootWobble()
        {
            if (visualRoot != null)
            {
                visualRoot.localRotation = Quaternion.identity;
                visualRoot.localPosition = visualRootIdleLocalPos;
            }
        }

        private void RestoreWeaponRestingPose()
        {
            if (weaponTransform == null) return;
            if (weaponIdleLocalScale.sqrMagnitude < 0.001f || Mathf.Abs(weaponIdleLocalScale.x) < 0.001f)
            {
                CacheRestingPose();
            }
            weaponTransform.localPosition = weaponIdleLocalPos;
            weaponTransform.localRotation = weaponIdleLocalRot;
            weaponTransform.localScale = weaponIdleLocalScale;
        }

        private void SetStunIndicatorActive(bool active)
        {
            if (stunIndicator != null && stunIndicator.gameObject.activeSelf)
            {
                stunIndicator.gameObject.SetActive(false);
            }

            if (active && groggyBar == null)
            {
                Vector3 barPos = stunIndicator != null
                    ? new Vector3(0f, stunIndicator.localPosition.y, -0.15f)
                    : new Vector3(0f, 1.56f, -0.15f);
                groggyBar = new OverheadBarVisual(transform, "EnemyGroggy_WhiteBar", barPos, 0.85f, 0.085f, Color.white, 54);
            }

            if (groggyBar != null)
            {
                groggyBar.SetVisible(active);
                if (active && enemyBase != null)
                {
                    groggyBar.SetNormalizedValue(enemyBase.GroggyNormalizedRemaining);
                }
            }
        }

        private Color GetCurrentBodyColor()
        {
            if (weaponStyle == EnemyWeaponStyle.Baton && !hasArmor)
            {
                return bodyGuardBrokenColor;
            }
            return bodyBaseColor;
        }

        private void SetRendererColor(MeshRenderer renderer, Color color)
        {
            if (renderer == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            renderer.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            propBlock.SetColor(LegacyColorProp, color);
            renderer.SetPropertyBlock(propBlock);
        }
    }
}
