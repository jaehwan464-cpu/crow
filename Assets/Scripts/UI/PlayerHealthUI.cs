using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using CROW.Player;

namespace CROW.UI
{
    public class PlayerHealthUI : MonoBehaviour
    {
        [Header("Target & Offset Settings")]
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private float offsetY = 1.65f;
        [SerializeField] private bool followPlayer = true;

        [Header("Timing Settings")]
        [SerializeField] private float stayDuration = 2.0f;
        [SerializeField] private float fadeDuration = 0.5f;

        [Header("Color Settings")]
        [SerializeField] private Color activeCellColor = new Color(0.15f, 0.9f, 1f, 1f);     // 네온 하늘색 (#26E6FF)
        [SerializeField] private Color lostCellColor = new Color(0.16f, 0.18f, 0.22f, 0.75f); // 어두운 회색 (#292E38)
        [SerializeField] private Color panelBackgroundColor = new Color(0.04f, 0.05f, 0.08f, 0.85f);

        [Header("UI Component References (Optional)")]
        [SerializeField] private Canvas rootCanvas;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private List<Image> cellImages = new List<Image>();

        private float stayTimer;
        private bool isFading;
        private bool isSubscribed;
        private Transform playerTransform;

        private void Awake()
        {
            EnsureUIHierarchy();
            BindPlayerHealth();
        }

        private void OnEnable()
        {
            BindPlayerHealth();
        }

        private void OnDisable()
        {
            UnbindPlayerHealth();
        }

        private void OnDestroy()
        {
            UnbindPlayerHealth();
        }

        private void Start()
        {
            BindPlayerHealth();
            UpdatePosition();

            // 시작 시에는 숨겨진 상태로 대기
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }
        }

        private void LateUpdate()
        {
            if (!isSubscribed)
            {
                BindPlayerHealth();
            }

            if (rootCanvas != null && rootCanvas.worldCamera == null)
            {
                rootCanvas.worldCamera = Camera.main;
            }

            UpdatePosition();
            UpdateFadeRoutine();
        }

        private void UpdatePosition()
        {
            if (playerTransform == null && playerHealth != null)
            {
                playerTransform = playerHealth.transform;
            }

            if (followPlayer && playerTransform != null)
            {
                transform.position = playerTransform.position + new Vector3(0f, offsetY, 0f);
                transform.rotation = Quaternion.identity;
            }
        }

        private void BindPlayerHealth()
        {
            if (playerHealth == null)
            {
                FindPlayerIfNeeded();
            }

            if (playerHealth != null)
            {
                playerTransform = playerHealth.transform;

                if (!isSubscribed)
                {
                    playerHealth.OnHealthChanged += HandleHealthChanged;
                    isSubscribed = true;
                    UpdateCellColors(playerHealth.CurrentHealth, playerHealth.MaxHealth);
                }
            }
        }

        private void UnbindPlayerHealth()
        {
            if (playerHealth != null && isSubscribed)
            {
                playerHealth.OnHealthChanged -= HandleHealthChanged;
                isSubscribed = false;
            }
        }

        private void HandleHealthChanged(int currentHealth, int maxHealth)
        {
            EnsureCellCount(maxHealth);
            UpdateCellColors(currentHealth, maxHealth);
            UpdatePosition();

            // 1.0f로 즉시 켜서 선명하게 표시
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 1f;
            }

            stayTimer = stayDuration;
            isFading = false;
        }

        private void UpdateFadeRoutine()
        {
            if (canvasGroup == null) return;

            if (stayTimer > 0f)
            {
                stayTimer -= Time.deltaTime;
                if (stayTimer <= 0f)
                {
                    stayTimer = 0f;
                    isFading = true;
                }
            }
            else if (isFading)
            {
                if (canvasGroup.alpha > 0f)
                {
                    float speed = 1f / Mathf.Max(0.05f, fadeDuration);
                    canvasGroup.alpha = Mathf.MoveTowards(canvasGroup.alpha, 0f, Time.deltaTime * speed);
                }
                else
                {
                    isFading = false;
                }
            }
        }

        private void UpdateCellColors(int currentHealth, int maxHealth)
        {
            EnsureCellCount(maxHealth);

            for (int i = 0; i < cellImages.Count; i++)
            {
                if (cellImages[i] == null) continue;

                bool isActive = i < currentHealth;
                cellImages[i].color = isActive ? activeCellColor : lostCellColor;
            }
        }

        private void EnsureCellCount(int maxHealth)
        {
            if (cellImages.Count == maxHealth) return;

            // 셀 개수 재동기화가 필요할 경우 재생성
            EnsureUIHierarchy(maxHealth);
        }

        private void FindPlayerIfNeeded()
        {
            if (playerHealth == null)
            {
                playerHealth = UnityEngine.Object.FindFirstObjectByType<PlayerHealth>();
            }

            if (playerHealth == null)
            {
                GameObject playerObj = GameObject.Find("Player_CROW");
                if (playerObj == null) playerObj = GameObject.FindWithTag("Player");
                if (playerObj != null)
                {
                    playerHealth = playerObj.GetComponent<PlayerHealth>();
                }
            }

            if (playerHealth != null)
            {
                playerTransform = playerHealth.transform;
            }
        }

        public void EnsureUIHierarchy(int totalCells = 3)
        {
            if (rootCanvas == null)
            {
                rootCanvas = GetComponent<Canvas>();
                if (rootCanvas == null)
                {
                    rootCanvas = gameObject.AddComponent<Canvas>();
                }
            }

            rootCanvas.renderMode = RenderMode.WorldSpace;
            if (rootCanvas.worldCamera == null)
            {
                rootCanvas.worldCamera = Camera.main;
            }
            rootCanvas.overrideSorting = true;
            rootCanvas.sortingOrder = 100;

            RectTransform canvasRect = rootCanvas.GetComponent<RectTransform>();
            canvasRect.sizeDelta = new Vector2(1.2f, 0.35f);
            canvasRect.localScale = Vector3.one;

            CanvasScaler scaler = GetComponent<CanvasScaler>();
            if (scaler == null) scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.dynamicPixelsPerUnit = 25f;

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
                if (canvasGroup == null)
                {
                    canvasGroup = gameObject.AddComponent<CanvasGroup>();
                }
            }

            Transform bgTransform = transform.Find("HealthBar_BG");
            GameObject bgObj;
            if (bgTransform == null)
            {
                bgObj = new GameObject("HealthBar_BG");
                bgObj.transform.SetParent(transform, false);
            }
            else
            {
                bgObj = bgTransform.gameObject;
            }

            RectTransform bgRect = bgObj.GetComponent<RectTransform>();
            if (bgRect == null) bgRect = bgObj.AddComponent<RectTransform>();

            float totalWidth = 0.9f;
            float totalHeight = 0.16f;
            bgRect.sizeDelta = new Vector2(totalWidth, totalHeight);
            bgRect.localPosition = Vector3.zero;

            Image bgImage = bgObj.GetComponent<Image>();
            if (bgImage == null) bgImage = bgObj.AddComponent<Image>();
            bgImage.color = panelBackgroundColor;

            cellImages.Clear();

            float cellSpacing = 0.04f;
            float cellWidth = (totalWidth - 0.08f - ((totalCells - 1) * cellSpacing)) / totalCells;
            float cellHeight = 0.08f;
            float startX = -((totalWidth - 0.08f) * 0.5f) + (cellWidth * 0.5f);

            for (int i = 0; i < totalCells; i++)
            {
                Transform existingCell = bgObj.transform.Find($"Cell_{i + 1}");
                GameObject cellObj;
                if (existingCell == null)
                {
                    cellObj = new GameObject($"Cell_{i + 1}");
                    cellObj.transform.SetParent(bgObj.transform, false);
                }
                else
                {
                    cellObj = existingCell.gameObject;
                }

                RectTransform cRect = cellObj.GetComponent<RectTransform>();
                if (cRect == null) cRect = cellObj.AddComponent<RectTransform>();
                cRect.sizeDelta = new Vector2(cellWidth, cellHeight);
                cRect.localPosition = new Vector3(startX + i * (cellWidth + cellSpacing), 0f, 0f);

                Image cImg = cellObj.GetComponent<Image>();
                if (cImg == null) cImg = cellObj.AddComponent<Image>();
                cellImages.Add(cImg);
            }
        }
    }
}
