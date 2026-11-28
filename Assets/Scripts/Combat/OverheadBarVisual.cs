using UnityEngine;

namespace CROW.Combat
{
    /// <summary>
    /// 머리 위 상태 게이지(적 그로기, 플레이어 돌진베기 후딜레이, 플레이어 스턴)를
    /// 동일한 픽셀 선명도의 도트 바(1x1 Unlit Sprite)로 표시하는 공용 경량 위젯입니다.
    /// </summary>
    public sealed class OverheadBarVisual
    {
        private static Sprite s_WhitePixelSprite;
        private static Material s_SharedUnlitSpriteMaterial;

        private readonly GameObject root;
        private readonly Transform fillTransform;
        private readonly SpriteRenderer fillRenderer;
        private readonly float width;
        private readonly float height;

        public GameObject Root => root;

        public OverheadBarVisual(
            Transform parent,
            string name,
            Vector3 localPos,
            float width,
            float height,
            Color fillColor,
            int sortingOrder = 52)
        {
            this.width = Mathf.Max(0.1f, width);
            this.height = Mathf.Max(0.02f, height);

            EnsureSharedAssets();

            root = new GameObject(name);
            root.transform.SetParent(parent, false);
            root.transform.localPosition = localPos;
            root.transform.localRotation = Quaternion.identity;
            root.transform.localScale = Vector3.one;

            const float padX = 0.055f;
            const float padY = 0.045f;

            CreateBarLayer(
                "Border",
                Vector3.zero,
                new Vector3(this.width + padX, this.height + padY, 1f),
                new Color(0.04f, 0.05f, 0.08f, 0.92f),
                sortingOrder);

            CreateBarLayer(
                "Track",
                new Vector3(0f, 0f, -0.005f),
                new Vector3(this.width, this.height, 1f),
                new Color(0.14f, 0.16f, 0.22f, 0.85f),
                sortingOrder + 1);

            GameObject fillObj = CreateBarLayer(
                "Fill",
                new Vector3(0f, 0f, -0.01f),
                new Vector3(this.width, this.height, 1f),
                fillColor,
                sortingOrder + 2,
                out fillRenderer);
            fillTransform = fillObj.transform;

            root.SetActive(false);
        }

        public void SetVisible(bool visible)
        {
            if (root != null && root.activeSelf != visible)
            {
                root.SetActive(visible);
            }
        }

        public void SetLocalPosition(Vector3 localPos)
        {
            if (root != null)
            {
                root.transform.localPosition = localPos;
            }
        }

        public void SetColor(Color fillColor)
        {
            if (fillRenderer != null)
            {
                fillRenderer.color = fillColor;
            }
        }

        /// <summary>
        /// 남은 비율 [0..1]에 맞춰 바가 오른쪽에서 왼쪽으로 줄어들도록 갱신합니다.
        /// </summary>
        public void SetNormalizedValue(float normalized)
        {
            if (root == null || fillTransform == null) return;

            float r = Mathf.Clamp01(normalized);
            if (root.transform.parent != null && root.transform.parent.lossyScale.x < 0f)
            {
                Vector3 rs = root.transform.localScale;
                rs.x = -Mathf.Abs(rs.x);
                root.transform.localScale = rs;
            }
            else if (root.transform.localScale.x < 0f)
            {
                Vector3 rs = root.transform.localScale;
                rs.x = Mathf.Abs(rs.x);
                root.transform.localScale = rs;
            }

            float w = width * r;
            fillTransform.localScale = new Vector3(w, height, 1f);
            fillTransform.localPosition = new Vector3(-0.5f * (width - w), 0f, -0.01f);
            if (fillRenderer != null)
            {
                fillRenderer.enabled = r > 0.005f;
            }
        }

        public void Destroy()
        {
            if (root == null) return;
            if (Application.isPlaying) Object.Destroy(root);
            else Object.DestroyImmediate(root);
        }

        private GameObject CreateBarLayer(string layerName, Vector3 localPos, Vector3 scale, Color col, int sortOrder)
        {
            return CreateBarLayer(layerName, localPos, scale, col, sortOrder, out _);
        }

        private GameObject CreateBarLayer(string layerName, Vector3 localPos, Vector3 scale, Color col, int sortOrder, out SpriteRenderer sr)
        {
            GameObject go = new GameObject(layerName);
            go.transform.SetParent(root.transform, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = scale;
            sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = s_WhitePixelSprite;
            if (s_SharedUnlitSpriteMaterial != null) sr.sharedMaterial = s_SharedUnlitSpriteMaterial;
            sr.color = col;
            sr.sortingOrder = sortOrder;
            return go;
        }

        private static void EnsureSharedAssets()
        {
            if (s_WhitePixelSprite == null)
            {
                Texture2D tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
                {
                    name = "OverheadBar_1x1",
                    filterMode = FilterMode.Point,
                    wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.HideAndDontSave
                };
                tex.SetPixel(0, 0, Color.white);
                tex.Apply();

                s_WhitePixelSprite = Sprite.Create(tex, new Rect(0f, 0f, 1f, 1f), new Vector2(0.5f, 0.5f), 1f);
                s_WhitePixelSprite.hideFlags = HideFlags.HideAndDontSave;
            }

            if (s_SharedUnlitSpriteMaterial == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null)
                {
                    s_SharedUnlitSpriteMaterial = new Material(sh) { hideFlags = HideFlags.HideAndDontSave };
                }
            }
        }
    }
}
