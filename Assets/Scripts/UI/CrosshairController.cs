using UnityEngine;
using UnityEngine.InputSystem;
using CROW.Combat;
using CROW.Player;

namespace CROW.UI
{
    [DefaultExecutionOrder(100)]
    public class CrosshairController : MonoBehaviour
    {
        [Header("Cyborg HUD Crosshair Settings")]
        [SerializeField] private Sprite normalCrosshairSprite;
        [SerializeField] private Sprite lockedCrosshairSprite;
        [SerializeField] private bool hideHardwareCursor = true;
        [SerializeField] private float hudScale = 1.05f;

        [Header("Legacy / Fallback")]
        [SerializeField] private Texture2D cursorTexture;
        [SerializeField] private Vector2 hotspot = new Vector2(16f, 16f);

        [Header("Tracking Settings")]
        [SerializeField] private Camera targetCamera;
        [SerializeField] private float worldZ = -0.5f;

        private SpriteRenderer crosshairRenderer;
        private Material crosshairMaterial;
        private PlayerVisualFeedback cachedPlayerVisualFeedback;
        private PlayerSkill_DashSlash cachedDashSkill;
        private int enemyLayerMask = -1;
        private float lockAnimBlend;

        private void Awake()
        {
            enemyLayerMask = LayerMask.GetMask("Enemy");
            EnsureHudCrosshairVisual();
        }

        private void Start()
        {
            if (targetCamera == null)
            {
                targetCamera = Camera.main;
            }

            // Legacy procedural MeshRenderer crossbars are always hidden
            var meshRenderers = GetComponentsInChildren<MeshRenderer>(true);
            for (int i = 0; i < meshRenderers.Length; i++)
            {
                meshRenderers[i].enabled = false;
            }

            EnsureHudCrosshairVisual();
            ApplyCursorMode(true);
            SyncToMouseWorldPosition();
        }

        private void EnsureHudCrosshairVisual()
        {
            if (normalCrosshairSprite == null && CrowSpriteVfxRegistry.Instance != null)
            {
                normalCrosshairSprite = CrowSpriteVfxRegistry.Instance.crosshairNormal;
            }
            if (lockedCrosshairSprite == null && CrowSpriteVfxRegistry.Instance != null)
            {
                lockedCrosshairSprite = CrowSpriteVfxRegistry.Instance.crosshairLock;
            }

            if (crosshairRenderer == null)
            {
                Transform existing = transform.Find("CyborgCrosshair_Sprite");
                GameObject go = existing != null ? existing.gameObject : new GameObject("CyborgCrosshair_Sprite");
                go.transform.SetParent(transform, false);
                go.transform.localPosition = Vector3.zero;
                crosshairRenderer = go.GetComponent<SpriteRenderer>();
                if (crosshairRenderer == null) crosshairRenderer = go.AddComponent<SpriteRenderer>();
            }

            if (crosshairMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null) crosshairMaterial = new Material(sh);
            }
            if (crosshairMaterial != null) crosshairRenderer.sharedMaterial = crosshairMaterial;
            crosshairRenderer.sortingOrder = 100;
            if (normalCrosshairSprite != null) crosshairRenderer.sprite = normalCrosshairSprite;
        }

        private void OnEnable()
        {
            if (Application.isPlaying)
            {
                ApplyCursorMode(true);
            }
        }

        private void OnDisable()
        {
            if (Application.isPlaying)
            {
                ApplyCursorMode(false);
            }
        }

        private void OnDestroy()
        {
            ApplyCursorMode(false);
            if (crosshairMaterial != null)
            {
                if (Application.isPlaying) Destroy(crosshairMaterial);
                else DestroyImmediate(crosshairMaterial);
            }
        }

        private void OnApplicationFocus(bool hasFocus)
        {
            if (Application.isPlaying && isActiveAndEnabled)
            {
                ApplyCursorMode(hasFocus && !PlayScreenCursorConfine.IsCursorReleased);
            }
        }

        private void LateUpdate()
        {
            bool released = PlayScreenCursorConfine.IsCursorReleased || KatanaGameLoopUI.IsBlockingGameplayInput;
            if (released && ((crosshairRenderer != null && crosshairRenderer.enabled) || !Cursor.visible))
            {
                ApplyCursorMode(false);
            }
            else if (!released && Application.isFocused && hideHardwareCursor && normalCrosshairSprite != null &&
                     (Cursor.visible || (crosshairRenderer != null && !crosshairRenderer.enabled)))
            {
                ApplyCursorMode(true);
            }

            SyncToMouseWorldPosition();
            UpdateCyborgHudReaction();
        }

        private void ApplyCursorMode(bool gameplayActive)
        {
            if (!gameplayActive)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                Cursor.visible = true;
                if (crosshairRenderer != null) crosshairRenderer.enabled = false;
                return;
            }

            if (hideHardwareCursor && normalCrosshairSprite != null)
            {
                Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
                Cursor.visible = false;
                if (crosshairRenderer != null) crosshairRenderer.enabled = true;
            }
            else
            {
                if (cursorTexture != null) Cursor.SetCursor(cursorTexture, hotspot, CursorMode.Auto);
                Cursor.visible = true;
                if (crosshairRenderer != null) crosshairRenderer.enabled = false;
            }
        }

        private void UpdateCyborgHudReaction()
        {
            if (crosshairRenderer == null || !crosshairRenderer.enabled) return;

            if (cachedPlayerVisualFeedback == null)
            {
                cachedPlayerVisualFeedback = Object.FindFirstObjectByType<PlayerVisualFeedback>();
            }
            if (cachedDashSkill == null && cachedPlayerVisualFeedback != null)
            {
                cachedDashSkill = cachedPlayerVisualFeedback.GetComponent<PlayerSkill_DashSlash>();
            }

            Color visorColor = cachedPlayerVisualFeedback != null
                ? cachedPlayerVisualFeedback.ActiveAccentColor
                : new Color(0.15f, 0.90f, 1.0f, 1.0f);

            bool isHoveringEnemy = enemyLayerMask != 0 && Physics2D.OverlapCircle(transform.position, 0.42f, enemyLayerMask) != null;
            bool isDashAiming = cachedDashSkill != null && cachedDashSkill.IsAiming;
            bool lockState = isHoveringEnemy || isDashAiming;

            float dt = Time.unscaledDeltaTime;
            lockAnimBlend = Mathf.MoveTowards(lockAnimBlend, lockState ? 1f : 0f, dt * 12f);

            if (lockedCrosshairSprite != null && normalCrosshairSprite != null)
            {
                crosshairRenderer.sprite = lockState ? lockedCrosshairSprite : normalCrosshairSprite;
            }

            float targetScale = hudScale * Mathf.Lerp(1.00f, 0.86f, lockAnimBlend);
            crosshairRenderer.transform.localScale = new Vector3(targetScale, targetScale, 1f);
            float rotZ = isDashAiming ? Mathf.Sin(Time.unscaledTime * 8f) * 10f : 0f;
            crosshairRenderer.transform.localRotation = Quaternion.Euler(0f, 0f, rotZ);

            Color hudTint = Color.Lerp(visorColor, Color.white, lockState ? 0.35f : 0.22f);
            hudTint.a = 0.98f;
            crosshairRenderer.color = hudTint;
        }

        private void SyncToMouseWorldPosition()
        {
            if (Mouse.current == null)
            {
                return;
            }

            if (targetCamera == null)
            {
                targetCamera = Camera.main;
                if (targetCamera == null)
                {
                    return;
                }
            }

            Vector2 mouseScreenPos = Mouse.current.position.ReadValue();
            float depthFromCamera = worldZ - targetCamera.transform.position.z;
            Vector3 worldPos = targetCamera.ScreenToWorldPoint(new Vector3(mouseScreenPos.x, mouseScreenPos.y, depthFromCamera));
            worldPos.z = worldZ;
            transform.position = worldPos;
        }
    }
}
