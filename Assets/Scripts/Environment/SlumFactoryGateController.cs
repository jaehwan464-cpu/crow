using UnityEngine;
using CROW.Combat;
using CROW.CameraSystem;
using CROW.UI;

namespace CROW.Environment
{
    /// <summary>
    /// 02_Slum_Late 마지막 공장 입구 제어 패널 & 개폐식 대형 장갑 정문 컨트롤러.
    /// 모든 구역 적 처치 후 패널 근처에서 E키를 누르면 정문이 위로 열리며 출구가 활성화됩니다.
    /// </summary>
    public class SlumFactoryGateController : MonoBehaviour
    {
        public static SlumFactoryGateController Instance { get; private set; }

        [SerializeField] private SpriteRenderer panelRenderer;
        [SerializeField] private Sprite lockedPanelSprite;
        [SerializeField] private Sprite unlockedPanelSprite;
        [SerializeField] private Transform gateDoorTransform;
        [SerializeField] private Collider2D gateBlockingCollider;
        [SerializeField] private float interactRadius = 2.8f;
        [SerializeField] private float doorSlideDistance = 4.85f;
        [SerializeField] private float doorOpenDuration = 1.05f;

        private Vector3 doorClosedLocalPos;
        private bool closedPosCached;
        private float openProgress;
        private Transform playerTransform;
        private GUIStyle cachedPromptStyle;
        private int cachedPromptFontSize = -1;

        public bool IsPanelActivated { get; private set; }
        public bool IsGateFullyOpen { get; private set; }

        public void Configure(
            SpriteRenderer panelSr,
            Sprite lockedSpr,
            Sprite unlockedSpr,
            Transform doorTr,
            Collider2D blockCol)
        {
            panelRenderer = panelSr;
            lockedPanelSprite = lockedSpr;
            unlockedPanelSprite = unlockedSpr;
            gateDoorTransform = doorTr;
            gateBlockingCollider = blockCol;
            if (gateDoorTransform != null)
            {
                doorClosedLocalPos = gateDoorTransform.localPosition;
                closedPosCached = true;
            }
        }

        private void Awake()
        {
            Instance = this;
            if (gateDoorTransform != null && !closedPosCached)
            {
                doorClosedLocalPos = gateDoorTransform.localPosition;
                closedPosCached = true;
            }
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        public void ResetGateState()
        {
            IsPanelActivated = false;
            IsGateFullyOpen = false;
            openProgress = 0f;
            if (panelRenderer != null && lockedPanelSprite != null)
            {
                panelRenderer.sprite = lockedPanelSprite;
            }
            if (gateDoorTransform != null && closedPosCached)
            {
                gateDoorTransform.localPosition = doorClosedLocalPos;
            }
            if (gateBlockingCollider != null)
            {
                gateBlockingCollider.enabled = true;
            }
        }

        public bool IsPlayerInRange()
        {
            if (playerTransform == null)
            {
                GameObject pl = GameObject.Find("Player_CROW");
                if (pl != null) playerTransform = pl.transform;
            }
            if (playerTransform == null) return false;
            return Vector2.Distance(playerTransform.position, transform.position) <= interactRadius;
        }

        public bool InteractOpenGate()
        {
            if (IsPanelActivated) return true;
            if (StageSectorManager.Instance != null && !StageSectorManager.Instance.IsStageAllCleared)
            {
                return false;
            }

            IsPanelActivated = true;
            if (panelRenderer != null && unlockedPanelSprite != null)
            {
                panelRenderer.sprite = unlockedPanelSprite;
            }
            if (Application.isPlaying)
            {
                CROW.Audio.SfxManager.PlayAtWorldPos(CROW.Audio.SfxId.GateLockdown, transform.position, 28f, 0.96f, 0.94f, 1.02f, 0.1f, respectSlowMoPitch: true);
                Hitbox.SpawnSparkEffect((Vector2)transform.position + new Vector2(0f, 1.1f), new Color(0.3f, 1f, 0.78f, 1f), 0.55f, 0.16f);
                if (CameraFollow.Instance != null)
                {
                    CameraFollow.Instance.Shake(0.18f, 0.35f);
                }
            }
            return true;
        }

        private void Update()
        {
            bool stageCleared = StageSectorManager.Instance == null || StageSectorManager.Instance.IsStageAllCleared;
            if (stageCleared && !IsPanelActivated && IsPlayerInRange())
            {
                bool ePressed = UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.eKey.wasPressedThisFrame;
                if (ePressed)
                {
                    InteractOpenGate();
                }
            }

            if (IsPanelActivated && !IsGateFullyOpen)
            {
                openProgress = Mathf.MoveTowards(openProgress, 1f, Time.deltaTime / Mathf.Max(0.1f, doorOpenDuration));
                float smooth = openProgress * openProgress * (3f - 2f * openProgress);
                if (gateDoorTransform != null && closedPosCached)
                {
                    gateDoorTransform.localPosition = doorClosedLocalPos + Vector3.up * (doorSlideDistance * smooth);
                }
                if (openProgress >= 0.65f && gateBlockingCollider != null && gateBlockingCollider.enabled)
                {
                    gateBlockingCollider.enabled = false;
                }
                if (openProgress >= 1f)
                {
                    IsGateFullyOpen = true;
                    if (gateBlockingCollider != null) gateBlockingCollider.enabled = false;
                }
            }
        }

        private void OnGUI()
        {
            if (StageSectorManager.Instance == null || !StageSectorManager.Instance.IsStageAllCleared) return;
            if (IsGateFullyOpen) return;

            string msg = IsPanelActivated
                ? "⚙ 공장 장갑 정문 개방 중..."
                : (IsPlayerInRange()
                    ? "▶ [E] 키를 눌러 공장 정문 제어 패널 작동 ◀"
                    : "공장 입구 제어 패널로 이동해 [E] 키로 정문을 여세요");

            float s = Mathf.Clamp(Screen.height / 1080f, 0.72f, 1.35f);
            int fSize = Mathf.Max(11, Mathf.RoundToInt(15f * s));
            if (cachedPromptStyle == null || cachedPromptFontSize != fSize)
            {
                cachedPromptFontSize = fSize;
                cachedPromptStyle = new GUIStyle(GUI.skin.label)
                {
                    font = CrowHudFontsAndArt.GetDisplayFont(),
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = fSize,
                    fontStyle = FontStyle.Bold
                };
            }

            float w = Mathf.Min(Screen.width - 32f * s, Mathf.Round(460f * s));
            float h = Mathf.Round(36f * s);
            Rect r = new Rect(Mathf.Round((Screen.width - w) * 0.5f), Mathf.Round(114f * s), w, h);
            Color prev = GUI.color;
            GUI.color = new Color(0.05f, 0.09f, 0.12f, 0.88f);
            GUI.DrawTexture(r, CrowHudFontsAndArt.WhiteTex);
            cachedPromptStyle.normal.textColor = IsPlayerInRange()
                ? new Color(0.35f, 1f, 0.72f, 1f)
                : new Color(0.95f, 0.86f, 0.52f, 1f);
            GUI.color = prev;
            GUI.Label(r, msg, cachedPromptStyle);
        }
    }
}
