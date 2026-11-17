using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using CROW.Player;

namespace CROW.UI
{
    [ExecuteAlways]
    public class PlayerHealthUI : MonoBehaviour
    {
        [Header("Target & Offset")]
        [SerializeField] private PlayerHealth playerHealth;
        [SerializeField] private float offsetY = 2.28f;
        [SerializeField] private bool followPlayer = true;

        [Header("Feather Blade Palette")]
        [SerializeField] private Color bladeFullColor = new Color(0.15f, 0.90f, 1.0f, 0.95f);     // Neon Cyan (#26E6FF)
        [SerializeField] private Color spineFullColor = new Color(0.90f, 0.98f, 1.0f, 1.0f);     // Pure Ice Glint
        [SerializeField] private Color socketFillColor = new Color(0.06f, 0.08f, 0.12f, 0.85f);   // Dark Translucent Socket
        [SerializeField] private Color dangerColor = new Color(1.0f, 0.12f, 0.22f, 1.0f);        // Blood Red (#FF1A35)

        [Header("Fade & Display Timers")]
        [SerializeField] private float fullHealthFadeDelay = 1.0f; // 완충 후 1.0초 뒤 페이드아웃
        [SerializeField] private float fadeSpeed = 3.0f;

        private Transform playerTransform;
        private MaterialPropertyBlock propBlock;
        private Material featherMat;
        private float currentAlpha = 0f;
        private float hideDelayTimer;
        private bool isSubscribed;
        private int lastObservedHealth = 3;

        private class FeatherSlot
        {
            public GameObject rootObj;
            public Transform transform;
            public MeshRenderer socketRenderer;
            public MeshRenderer fillRenderer;
            public MeshRenderer spineRenderer;
            public Vector3 baseLocalPos;
            public Quaternion baseLocalRot;
            public Vector3 baseLocalScale;
            public float scalePunch = 1f;
            public float flashTimer = 0f;
            public bool isBroken;
        }

        private sealed class PooledShard
        {
            public GameObject obj;
            public MeshRenderer mr;
            public bool inUse;
        }

        private readonly List<FeatherSlot> featherSlots = new List<FeatherSlot>();
        private readonly List<PooledShard> shardPool = new List<PooledShard>(12);
        private Mesh sharedSocketMesh;
        private Mesh sharedFillMesh;
        private Mesh sharedSpineMesh;
        private Mesh sharedShardQuadMesh;

        private static readonly int BaseColorProp = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorProp = Shader.PropertyToID("_Color");

        private void Awake()
        {
            propBlock = new MaterialPropertyBlock();
            CreateSharedMaterial();
            EnsureFeatherHierarchy();
            BindPlayerHealth();
        }

        private void OnEnable()
        {
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            CreateSharedMaterial();
            EnsureFeatherHierarchy();
            BindPlayerHealth();
        }

        private void OnDisable()
        {
            UnbindPlayerHealth();
            CleanupShards();
        }

        private void OnDestroy()
        {
            UnbindPlayerHealth();
            DestroyShardPool();
            DestroyMesh(ref sharedSocketMesh);
            DestroyMesh(ref sharedFillMesh);
            DestroyMesh(ref sharedSpineMesh);
            DestroyMesh(ref sharedShardQuadMesh);
            if (featherMat != null)
            {
                if (Application.isPlaying) Destroy(featherMat);
                else DestroyImmediate(featherMat);
            }
        }

        private void DestroyMesh(ref Mesh m)
        {
            if (m != null)
            {
                if (Application.isPlaying) Destroy(m);
                else DestroyImmediate(m);
                m = null;
            }
        }

        private void CreateSharedMaterial()
        {
            if (featherMat == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                featherMat = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));
            }
        }

        private void Start()
        {
            EnsureFeatherHierarchy();
            BindPlayerHealth();
            int hp = playerHealth != null ? playerHealth.CurrentHealth : 3;
            lastObservedHealth = hp;
            currentAlpha = hp < 3 ? 1f : 0f;
            ApplySlotColors(hp);
            UpdateAlphaToRenderers();
        }

        private void LateUpdate()
        {
            if (featherSlots.Count == 0 || transform.childCount == 0)
            {
                EnsureFeatherHierarchy();
            }

            if (!isSubscribed)
            {
                BindPlayerHealth();
            }

            UpdatePosition();
            UpdateAnimations();
            UpdateFadeAndVisibility();
        }

        private void UpdatePosition()
        {
            if (playerTransform == null && playerHealth != null)
            {
                playerTransform = playerHealth.transform;
            }

            if (followPlayer && playerTransform != null)
            {
                transform.position = playerTransform.position + Vector3.up * offsetY;
                transform.rotation = Quaternion.identity;
            }
        }

        private void BindPlayerHealth()
        {
            if (playerHealth == null)
            {
                playerHealth = GetComponentInParent<PlayerHealth>();
                if (playerHealth == null)
                {
                    playerHealth = Object.FindFirstObjectByType<PlayerHealth>();
                }
            }

            if (playerHealth != null)
            {
                playerTransform = playerHealth.transform;

                if (!isSubscribed)
                {
                    playerHealth.OnHealthChanged += HandleHealthChanged;
                    isSubscribed = true;
                    lastObservedHealth = playerHealth.CurrentHealth;
                    ApplySlotColors(playerHealth.CurrentHealth);

                    if (playerHealth.CurrentHealth >= playerHealth.MaxHealth)
                    {
                        currentAlpha = 0f;
                        hideDelayTimer = 0f;
                        UpdateAlphaToRenderers();
                    }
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
            int prevHealth = lastObservedHealth;
            lastObservedHealth = currentHealth;

            // Damage taken
            if (currentHealth < prevHealth)
            {
                currentAlpha = 1f;
                hideDelayTimer = fullHealthFadeDelay;

                // Trigger shatter on lost feathers
                for (int i = currentHealth; i < prevHealth; i++)
                {
                    if (i >= 0 && i < featherSlots.Count)
                    {
                        TriggerShatterVFX(featherSlots[i]);
                    }
                }
            }
            // Health recovered
            else if (currentHealth > prevHealth)
            {
                currentAlpha = 1f;

                // Reconstructed feather flash and scale punch
                for (int i = prevHealth; i < currentHealth; i++)
                {
                    if (i >= 0 && i < featherSlots.Count)
                    {
                        featherSlots[i].scalePunch = 1.35f;
                        featherSlots[i].flashTimer = 0.12f;
                    }
                }

                if (currentHealth >= maxHealth)
                {
                    hideDelayTimer = fullHealthFadeDelay;
                }
            }
            // Full health reset (e.g. death respawn or R fast restart)
            else if (currentHealth == maxHealth)
            {
                currentAlpha = 0f;
                hideDelayTimer = 0f;
            }

            ApplySlotColors(currentHealth);
        }

        private void UpdateAnimations()
        {
            float dt = Time.deltaTime;
            for (int i = 0; i < featherSlots.Count; i++)
            {
                var slot = featherSlots[i];
                if (slot == null || slot.transform == null) continue;

                // Scale punch decay
                if (slot.scalePunch > 1f)
                {
                    slot.scalePunch = Mathf.MoveTowards(slot.scalePunch, 1f, dt * 2.8f);
                }

                // Flash timer decay
                if (slot.flashTimer > 0f)
                {
                    slot.flashTimer = Mathf.Max(0f, slot.flashTimer - dt);
                }

                slot.transform.localScale = slot.baseLocalScale * slot.scalePunch;
            }
        }

        private void UpdateFadeAndVisibility()
        {
            float dt = Time.deltaTime;
            int curHp = playerHealth != null ? playerHealth.CurrentHealth : 3;
            int maxHp = playerHealth != null ? playerHealth.MaxHealth : 3;

            // While damaged (curHp < maxHp), remain fully visible
            if (curHp < maxHp)
            {
                currentAlpha = 1f;
                hideDelayTimer = fullHealthFadeDelay;
            }
            else
            {
                // Full health: count down hold timer then fade out
                if (hideDelayTimer > 0f)
                {
                    hideDelayTimer -= dt;
                }
                else
                {
                    if (currentAlpha > 0f)
                    {
                        currentAlpha = Mathf.MoveTowards(currentAlpha, 0f, dt * fadeSpeed);
                    }
                }
            }

            UpdateAlphaToRenderers();
        }

        private void ApplySlotColors(int currentHealth)
        {
            for (int i = 0; i < featherSlots.Count; i++)
            {
                var slot = featherSlots[i];
                if (slot == null) continue;

                bool isActive = i < currentHealth;
                slot.isBroken = !isActive;

                if (slot.fillRenderer != null)
                {
                    slot.fillRenderer.enabled = isActive;
                }
                if (slot.spineRenderer != null)
                {
                    slot.spineRenderer.enabled = isActive;
                }
            }
        }

        private void UpdateAlphaToRenderers()
        {
            bool visible = currentAlpha > 0.005f;
            int curHp = playerHealth != null ? playerHealth.CurrentHealth : 3;
            bool isDanger = curHp == 1;
            float dangerPulse = isDanger ? (Mathf.Sin(Time.time * 15f) * 0.5f + 0.5f) : 0f;
            Color activeBlade = isDanger ? Color.Lerp(dangerColor, new Color(1f, 0.45f, 0.55f, 1f), dangerPulse) : bladeFullColor;

            for (int i = 0; i < featherSlots.Count; i++)
            {
                var slot = featherSlots[i];
                if (slot == null) continue;

                if (slot.rootObj != null && slot.rootObj.activeSelf != visible)
                {
                    slot.rootObj.SetActive(visible);
                }

                if (!visible) continue;

                // Socket
                if (slot.socketRenderer != null)
                {
                    Color sCol = socketFillColor;
                    sCol.a *= currentAlpha;
                    SetRendererColor(slot.socketRenderer, sCol);
                }

                // Fill
                if (slot.fillRenderer != null && slot.fillRenderer.enabled)
                {
                    Color fCol = slot.flashTimer > 0f ? Color.white : activeBlade;
                    fCol.a *= currentAlpha;
                    SetRendererColor(slot.fillRenderer, fCol);
                }

                // Spine
                if (slot.spineRenderer != null && slot.spineRenderer.enabled)
                {
                    Color spCol = slot.flashTimer > 0f ? Color.white : spineFullColor;
                    spCol.a *= currentAlpha;
                    SetRendererColor(slot.spineRenderer, spCol);
                }
            }
        }

        private void SetRendererColor(MeshRenderer mr, Color color)
        {
            if (mr == null) return;
            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            mr.GetPropertyBlock(propBlock);
            propBlock.SetColor(BaseColorProp, color);
            propBlock.SetColor(ColorProp, color);
            mr.SetPropertyBlock(propBlock);
        }

        private void TriggerShatterVFX(FeatherSlot slot)
        {
            if (!Application.isPlaying) return;
            if (slot == null || slot.transform == null) return;
            if (!gameObject.activeInHierarchy) return;

            Vector3 origin = slot.transform.position;
            for (int i = 0; i < 4; i++)
            {
                StartCoroutine(ShardRoutine(origin, i));
            }
        }

        private Mesh GetOrCreateShardQuadMesh()
        {
            if (sharedShardQuadMesh != null) return sharedShardQuadMesh;

            Mesh mesh = new Mesh { name = "FeatherShardQuad" };
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            sharedShardQuadMesh = mesh;
            return sharedShardQuadMesh;
        }

        private PooledShard AcquirePooledShard(int shardIndex)
        {
            for (int i = 0; i < shardPool.Count; i++)
            {
                if (shardPool[i] != null && shardPool[i].obj != null && !shardPool[i].inUse)
                {
                    shardPool[i].inUse = true;
                    return shardPool[i];
                }
            }

            GameObject shard = new GameObject($"FeatherShard_{shardIndex}");
            MeshFilter mf = shard.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreateShardQuadMesh();
            MeshRenderer mr = shard.AddComponent<MeshRenderer>();
            mr.sharedMaterial = featherMat;
            mr.sortingOrder = 48;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;

            var pooled = new PooledShard { obj = shard, mr = mr, inUse = true };
            shardPool.Add(pooled);
            return pooled;
        }

        private IEnumerator ShardRoutine(Vector3 origin, int shardIndex)
        {
            PooledShard pooled = AcquirePooledShard(shardIndex);
            GameObject shard = pooled.obj;
            MeshRenderer mr = pooled.mr;
            mr.sharedMaterial = featherMat;
            shard.transform.position = origin;
            shard.transform.rotation = Quaternion.identity;
            shard.transform.localScale = new Vector3(0.045f, 0.085f, 1f);
            shard.SetActive(true);

            float angle = Random.Range(-40f, 40f) + (shardIndex * 90f);
            Vector2 velocity = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad) + 0.8f).normalized * Random.Range(1.8f, 3.2f);
            float rotSpeed = Random.Range(-360f, 360f);

            float duration = 0.22f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                if (shard == null || !pooled.inUse) yield break;

                float dt = Time.deltaTime;
                elapsed += dt;
                float t = elapsed / duration;

                shard.transform.position += (Vector3)(velocity * dt);
                shard.transform.Rotate(0f, 0f, rotSpeed * dt);
                velocity.y -= 9.8f * dt;

                Color colVal = Color.Lerp(Color.white, bladeFullColor, t);
                colVal.a = (1f - t) * currentAlpha;
                SetRendererColor(mr, colVal);

                yield return null;
            }

            pooled.inUse = false;
            if (shard != null) shard.SetActive(false);
        }

        private void CleanupShards()
        {
            for (int i = 0; i < shardPool.Count; i++)
            {
                if (shardPool[i] != null)
                {
                    shardPool[i].inUse = false;
                    if (shardPool[i].obj != null) shardPool[i].obj.SetActive(false);
                }
            }
        }

        private void DestroyShardPool()
        {
            for (int i = 0; i < shardPool.Count; i++)
            {
                if (shardPool[i] != null && shardPool[i].obj != null)
                {
                    if (Application.isPlaying) Destroy(shardPool[i].obj);
                    else DestroyImmediate(shardPool[i].obj);
                }
            }
            shardPool.Clear();
        }

        public void EnsureFeatherHierarchy()
        {
            CreateSharedMaterial();
            if (featherSlots.Count == 3 && transform.childCount == 3)
            {
                return;
            }

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(transform.GetChild(i).gameObject);
                else DestroyImmediate(transform.GetChild(i).gameObject);
            }
            featherSlots.Clear();

            if (sharedSocketMesh == null) sharedSocketMesh = CreateFeatherMesh(1.16f, 1.16f);
            if (sharedFillMesh == null) sharedFillMesh = CreateFeatherMesh(1.0f, 1.0f);
            if (sharedSpineMesh == null) sharedSpineMesh = CreateSpineMesh(1.0f, 1.0f);
            Mesh socketMesh = sharedSocketMesh;
            Mesh fillMesh = sharedFillMesh;
            Mesh spineMesh = sharedSpineMesh;

            Vector3[] positions = new Vector3[]
            {
                new Vector3(-0.21f, -0.01f, 0f),
                new Vector3(0f, 0.02f, 0f),
                new Vector3(0.21f, -0.01f, 0f)
            };

            Quaternion[] rotations = new Quaternion[]
            {
                Quaternion.Euler(0f, 0f, 13f),
                Quaternion.identity,
                Quaternion.Euler(0f, 0f, -13f)
            };

            Vector3[] scales = new Vector3[]
            {
                new Vector3(0.92f, 0.92f, 1f),
                new Vector3(1.05f, 1.05f, 1f),
                new Vector3(0.92f, 0.92f, 1f)
            };

            for (int i = 0; i < 3; i++)
            {
                GameObject root = new GameObject($"FeatherSlot_{i}");
                root.transform.SetParent(transform, false);
                root.transform.localPosition = positions[i];
                root.transform.localRotation = rotations[i];
                root.transform.localScale = scales[i];

                // Socket
                GameObject sockObj = new GameObject("Socket");
                sockObj.transform.SetParent(root.transform, false);
                MeshFilter sMf = sockObj.AddComponent<MeshFilter>();
                sMf.sharedMesh = socketMesh;
                MeshRenderer sMr = sockObj.AddComponent<MeshRenderer>();
                sMr.sharedMaterial = featherMat;
                sMr.sortingOrder = 45;
                sMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                sMr.receiveShadows = false;

                // Fill
                GameObject fillObj = new GameObject("Fill");
                fillObj.transform.SetParent(root.transform, false);
                MeshFilter fMf = fillObj.AddComponent<MeshFilter>();
                fMf.sharedMesh = fillMesh;
                MeshRenderer fMr = fillObj.AddComponent<MeshRenderer>();
                fMr.sharedMaterial = featherMat;
                fMr.sortingOrder = 46;
                fMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                fMr.receiveShadows = false;

                // Spine
                GameObject spineObj = new GameObject("Spine");
                spineObj.transform.SetParent(root.transform, false);
                MeshFilter spMf = spineObj.AddComponent<MeshFilter>();
                spMf.sharedMesh = spineMesh;
                MeshRenderer spMr = spineObj.AddComponent<MeshRenderer>();
                spMr.sharedMaterial = featherMat;
                spMr.sortingOrder = 47;
                spMr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                spMr.receiveShadows = false;

                FeatherSlot slot = new FeatherSlot
                {
                    rootObj = root,
                    transform = root.transform,
                    socketRenderer = sMr,
                    fillRenderer = fMr,
                    spineRenderer = spMr,
                    baseLocalPos = positions[i],
                    baseLocalRot = rotations[i],
                    baseLocalScale = scales[i],
                    scalePunch = 1f,
                    flashTimer = 0f,
                    isBroken = false
                };

                featherSlots.Add(slot);
            }
        }

        private Mesh CreateFeatherMesh(float scaleX, float scaleY)
        {
            Mesh mesh = new Mesh();
            mesh.hideFlags = HideFlags.DontSave;
            mesh.name = "FeatherBladeMesh";

            Vector3[] vertices = new Vector3[9];
            vertices[0] = new Vector3(0f, 0.18f * scaleY, 0f);
            vertices[1] = new Vector3(0.06f * scaleX, 0.08f * scaleY, 0f);
            vertices[2] = new Vector3(0.075f * scaleX, -0.02f * scaleY, 0f);
            vertices[3] = new Vector3(0.04f * scaleX, -0.12f * scaleY, 0f);
            vertices[4] = new Vector3(0f, -0.16f * scaleY, 0f);
            vertices[5] = new Vector3(-0.04f * scaleX, -0.12f * scaleY, 0f);
            vertices[6] = new Vector3(-0.075f * scaleX, -0.02f * scaleY, 0f);
            vertices[7] = new Vector3(-0.06f * scaleX, 0.08f * scaleY, 0f);
            vertices[8] = new Vector3(0f, 0f, 0f);

            int[] triangles = new int[]
            {
                0, 1, 8,
                1, 2, 8,
                2, 3, 8,
                3, 4, 8,
                4, 5, 8,
                5, 6, 8,
                6, 7, 8,
                7, 0, 8
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        private Mesh CreateSpineMesh(float scaleX, float scaleY)
        {
            Mesh mesh = new Mesh();
            mesh.hideFlags = HideFlags.DontSave;
            mesh.name = "FeatherSpineMesh";

            float halfW = 0.007f * scaleX;
            Vector3[] vertices = new Vector3[4];
            vertices[0] = new Vector3(-halfW, -0.15f * scaleY, 0f);
            vertices[1] = new Vector3(halfW, -0.15f * scaleY, 0f);
            vertices[2] = new Vector3(halfW, 0.17f * scaleY, 0f);
            vertices[3] = new Vector3(-halfW, 0.17f * scaleY, 0f);

            int[] triangles = new int[]
            {
                0, 2, 1,
                0, 3, 2
            };

            mesh.vertices = vertices;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
