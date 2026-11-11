using System;
using System.Collections.Generic;
using UnityEngine;

namespace CROW.Environment
{
    /// <summary>
    /// 적(AI) 전용 포탈형 배경 계단문(Stair Door).
    /// 플레이어는 상호작용할 수 없으며, 2D NavMesh 경로 탐색 시 짝지어진 층의 문(pairedDoor)과
    /// 양방향 층간 이동 통로로 연결됩니다.
    /// </summary>
    [ExecuteAlways]
    public class EnemyStairDoor : MonoBehaviour
    {
        private static readonly List<EnemyStairDoor> s_AllDoors = new List<EnemyStairDoor>(16);
        private static EnemyStairDoor[] s_CachedDoorsArray = Array.Empty<EnemyStairDoor>();
        private static bool s_ArrayDirty = true;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int LegacyColorProp = Shader.PropertyToID("_Color");

        public static IReadOnlyList<EnemyStairDoor> AllDoors => s_AllDoors;

        public static EnemyStairDoor[] GetCachedDoors()
        {
            if (s_AllDoors.Count == 0)
            {
                var found = FindObjectsByType<EnemyStairDoor>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
                for (int i = 0; i < found.Length; i++)
                {
                    if (found[i] != null && !s_AllDoors.Contains(found[i]))
                    {
                        s_AllDoors.Add(found[i]);
                    }
                }
                s_ArrayDirty = true;
            }
            if (s_ArrayDirty || s_CachedDoorsArray.Length != s_AllDoors.Count)
            {
                s_CachedDoorsArray = s_AllDoors.ToArray();
                s_ArrayDirty = false;
            }
            return s_CachedDoorsArray;
        }

        [Header("Portal Link")]
        [SerializeField] private EnemyStairDoor pairedDoor;
        [SerializeField] private float travelDuration = 0.45f;

        [Header("Visual References")]
        [SerializeField] private Renderer doorPanelRenderer;
        [SerializeField] private Renderer neonIndicatorRenderer;
        [SerializeField] private Renderer neonSeamRenderer;
        [SerializeField] private Color panelBaseColor = new Color(0.11f, 0.12f, 0.16f, 1f);
        [SerializeField] private Color idleNeonColor = new Color(0.95f, 0.30f, 0.12f, 1f);
        [SerializeField] private Color activeNeonColor = new Color(1.0f, 0.85f, 0.18f, 1f);

        private MaterialPropertyBlock propBlock;
        private float activePulseTimer = 0f;

        public EnemyStairDoor PairedDoor => pairedDoor;
        public float TravelDuration => Mathf.Max(0.15f, travelDuration);
        public float EntryX => transform.position.x;
        public float FloorY => transform.position.y;

        public void ConfigurePair(EnemyStairDoor other, float duration = 0.45f)
        {
            pairedDoor = other;
            travelDuration = Mathf.Max(0.15f, duration);
            if (other != null && other.pairedDoor == null)
            {
                other.pairedDoor = this;
            }
        }

        public void SetVisualRenderers(Renderer panel, Renderer headerNeon, Renderer seamNeon)
        {
            doorPanelRenderer = panel;
            neonIndicatorRenderer = headerNeon;
            neonSeamRenderer = seamNeon;
            ApplyVisualState(0f);
        }

        /// <summary>
        /// 적이 계단문에 진입하거나 반대쪽 문으로 출현하기 직전에 경고 네온을 점멸시킵니다.
        /// </summary>
        public void NotifyEnemyTransit()
        {
            activePulseTimer = 0.35f;
            ApplyVisualState(1f);
        }

        private void Awake()
        {
            propBlock = new MaterialPropertyBlock();
            AutoBindRenderers();
            SyncReciprocalLink();
            ApplyVisualState(0f);
        }

        private void OnValidate()
        {
            AutoBindRenderers();
            SyncReciprocalLink();
        }

        private void OnEnable()
        {
            if (!s_AllDoors.Contains(this))
            {
                s_AllDoors.Add(this);
                s_ArrayDirty = true;
            }
            ApplyVisualState(0f);
        }

        private void OnDisable()
        {
            if (s_AllDoors.Remove(this))
            {
                s_ArrayDirty = true;
            }
        }

        private void Update()
        {
            if (activePulseTimer > 0f)
            {
                activePulseTimer -= Time.deltaTime;
                float t = Mathf.Clamp01(activePulseTimer / 0.35f);
                ApplyVisualState(t);
            }
        }

        private void SyncReciprocalLink()
        {
            if (pairedDoor != null && pairedDoor != this && pairedDoor.pairedDoor == null)
            {
                pairedDoor.pairedDoor = this;
            }
        }

        private void AutoBindRenderers()
        {
            if (doorPanelRenderer == null)
            {
                Transform p = transform.Find("DoorPanel");
                if (p != null) doorPanelRenderer = p.GetComponent<Renderer>();
            }
            if (neonIndicatorRenderer == null)
            {
                Transform h = transform.Find("DoorNeon_Header");
                if (h != null) neonIndicatorRenderer = h.GetComponent<Renderer>();
            }
            if (neonSeamRenderer == null)
            {
                Transform s = transform.Find("DoorNeon_Seam");
                if (s != null) neonSeamRenderer = s.GetComponent<Renderer>();
            }
        }

        private void ApplyVisualState(float pulseNormalized)
        {
            Color panelColor = Color.Lerp(panelBaseColor, new Color(0.24f, 0.18f, 0.16f, 1f), pulseNormalized);
            Color neonColor = Color.Lerp(idleNeonColor, activeNeonColor, pulseNormalized);

            SetRendererColor(doorPanelRenderer, panelColor);
            SetRendererColor(neonIndicatorRenderer, neonColor);
            SetRendererColor(neonSeamRenderer, neonColor);
        }

        private void SetRendererColor(Renderer r, Color color)
        {
            if (r == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();

            r.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            propBlock.SetColor(LegacyColorProp, color);
            r.SetPropertyBlock(propBlock);
        }
    }
}
