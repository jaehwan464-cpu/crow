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
        [SerializeField] private float offsetY = 2.40f;
        [SerializeField] private bool followPlayer = true;

        [Header("Feather Sprites")]
        [SerializeField] private Sprite featherFullSprite;
        [SerializeField] private Sprite featherBrokenSprite;

        [Header("Feather Blade Palette")]
        [SerializeField] private Color bladeFullColor = new Color(0.15f, 0.90f, 1.0f, 0.95f);     // Neon Cyan (#26E6FF)
        [SerializeField] private Color spineFullColor = new Color(0.90f, 0.98f, 1.0f, 1.0f);     // Pure Ice Glint
        [SerializeField] private Color socketFillColor = new Color(0.75f, 0.80f, 0.90f, 0.85f);   // Broken Socket Tint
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
            public SpriteRenderer socketRenderer;
            public SpriteRenderer fillRenderer;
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
            public SpriteRenderer sr;
            public bool inUse;
        }

        private readonly List<FeatherSlot> featherSlots = new List<FeatherSlot>();
        private readonly List<PooledShard> shardPool = new List<PooledShard>(12);
        private static Sprite s_PixelShardSprite;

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
            if (featherMat != null)
            {
                if (Application.isPlaying) Destroy(featherMat);
                else DestroyImmediate(featherMat);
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
                if (slot.socketRenderer != null)
                {
                    slot.socketRenderer.enabled = !isActive || featherBrokenSprite == null;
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

                // Socket (Broken crow feather outline when lost)
                if (slot.socketRenderer != null && slot.socketRenderer.enabled)
                {
                    Color sCol = socketFillColor;
                    sCol.a *= currentAlpha;
                    slot.socketRenderer.color = sCol;
                }

                // Fill (Real pixel-art crow feather tinted to neon cyan / danger crimson)
                if (slot.fillRenderer != null && slot.fillRenderer.enabled)
                {
                    Color fCol = slot.flashTimer > 0f ? Color.white : activeBlade;
                    fCol.a *= currentAlpha;
                    slot.fillRenderer.color = fCol;
                }
            }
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

        private static Sprite GetOrCreateShardSprite()
        {
            if (s_PixelShardSprite != null) return s_PixelShardSprite;
            Texture2D tex = new Texture2D(2, 4, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            Color32 w = new Color32(255, 255, 255, 255);
            Color32 c = new Color32(210, 245, 255, 220);
            tex.SetPixels32(new[] { c, w, w, w, w, c, c, c });
            tex.Apply();
            s_PixelShardSprite = Sprite.Create(tex, new Rect(0f, 0f, 2f, 4f), new Vector2(0.5f, 0.5f), 48f);
            s_PixelShardSprite.hideFlags = HideFlags.HideAndDontSave;
            return s_PixelShardSprite;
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
            SpriteRenderer sr = shard.AddComponent<SpriteRenderer>();
            sr.sprite = GetOrCreateShardSprite();
            if (featherMat != null) sr.sharedMaterial = featherMat;
            sr.sortingOrder = 48;

            var pooled = new PooledShard { obj = shard, sr = sr, inUse = true };
            shardPool.Add(pooled);
            return pooled;
        }

        private IEnumerator ShardRoutine(Vector3 origin, int shardIndex)
        {
            PooledShard pooled = AcquirePooledShard(shardIndex);
            GameObject shard = pooled.obj;
            SpriteRenderer sr = pooled.sr;
            if (featherMat != null) sr.sharedMaterial = featherMat;
            shard.transform.position = origin;
            shard.transform.rotation = Quaternion.identity;
            shard.transform.localScale = Vector3.one;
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
                sr.color = colVal;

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
#if UNITY_EDITOR
            if (featherFullSprite == null)
            {
                featherFullSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/UI/Feather/Feather_Full.png");
            }
            if (featherBrokenSprite == null)
            {
                featherBrokenSprite = UnityEditor.AssetDatabase.LoadAssetAtPath<Sprite>("Assets/Sprites/UI/Feather/Feather_Broken.png");
            }
#endif
            if (featherSlots.Count == 3 && transform.childCount == 3 && featherSlots[0].fillRenderer != null)
            {
                for (int i = 0; i < 3; i++)
                {
                    if (featherSlots[i].fillRenderer != null && featherFullSprite != null) featherSlots[i].fillRenderer.sprite = featherFullSprite;
                    if (featherSlots[i].socketRenderer != null && featherBrokenSprite != null) featherSlots[i].socketRenderer.sprite = featherBrokenSprite;
                }
                return;
            }

            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                if (Application.isPlaying) Destroy(transform.GetChild(i).gameObject);
                else DestroyImmediate(transform.GetChild(i).gameObject);
            }
            featherSlots.Clear();

            Vector3[] positions = new Vector3[]
            {
                new Vector3(-0.22f, -0.02f, 0f),
                new Vector3(0f, 0.02f, 0f),
                new Vector3(0.22f, -0.02f, 0f)
            };

            Quaternion[] rotations = new Quaternion[]
            {
                Quaternion.Euler(0f, 0f, 14f),
                Quaternion.identity,
                Quaternion.Euler(0f, 0f, -14f)
            };

            Vector3[] scales = new Vector3[]
            {
                new Vector3(0.82f, 0.82f, 1f),
                new Vector3(0.94f, 0.94f, 1f),
                new Vector3(0.82f, 0.82f, 1f)
            };

            for (int i = 0; i < 3; i++)
            {
                GameObject root = new GameObject($"FeatherSlot_{i}");
                root.transform.SetParent(transform, false);
                root.transform.localPosition = positions[i];
                root.transform.localRotation = rotations[i];
                root.transform.localScale = scales[i];

                // Broken Socket Sprite
                GameObject sockObj = new GameObject("Socket");
                sockObj.transform.SetParent(root.transform, false);
                SpriteRenderer sSr = sockObj.AddComponent<SpriteRenderer>();
                sSr.sprite = featherBrokenSprite != null ? featherBrokenSprite : featherFullSprite;
                if (featherMat != null) sSr.sharedMaterial = featherMat;
                sSr.sortingOrder = 45;

                // Full Real Feather Sprite
                GameObject fillObj = new GameObject("Fill");
                fillObj.transform.SetParent(root.transform, false);
                SpriteRenderer fSr = fillObj.AddComponent<SpriteRenderer>();
                fSr.sprite = featherFullSprite;
                if (featherMat != null) fSr.sharedMaterial = featherMat;
                fSr.sortingOrder = 46;

                FeatherSlot slot = new FeatherSlot
                {
                    rootObj = root,
                    transform = root.transform,
                    socketRenderer = sSr,
                    fillRenderer = fSr,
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
    }
}
