using System.Collections.Generic;
using UnityEngine;
using CROW.Combat;

namespace CROW.Player
{
    public struct DashLockTarget
    {
        public int EntityId;
        public Vector2 Position;
        public bool IsOnAimLine;
        public bool WillDieOnCast;
    }

    public class DashSlashIndicator : MonoBehaviour
    {
        private sealed class LockBracketSlot
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
            public SpriteRenderer KillMarkRenderer;
        }

        private static Sprite s_KatanaCutLineSprite;

        private LineRenderer rangeCircleRenderer;
        private LineRenderer aimLineRenderer;
        private LineRenderer[] rangeTickRenderers;

        private GameObject rangeCircleObj;
        private GameObject aimLineObj;

        private Material lineMaterial;
        private Material texturedLineMaterial;
        private Material spriteMaterial;
        private readonly int circleSegments = 64;

        private Color currentAccentColor = new Color(0.15f, 0.90f, 1.0f, 1.0f);
        private readonly List<LockBracketSlot> bracketPool = new List<LockBracketSlot>(8);
        private readonly List<DashLockTarget> singleTargetScratch = new List<DashLockTarget>(1);
        private readonly Dictionary<int, float> aimSnapTimers = new Dictionary<int, float>(16);
        private HashSet<int> prevAimLockedIds = new HashSet<int>();
        private HashSet<int> currAimLockedIds = new HashSet<int>();
        private readonly List<int> staleTimerKeys = new List<int>(16);

        private void Awake()
        {
            EnsureResources();
        }

        private void EnsureResources()
        {
            if (lineMaterial == null)
            {
                Shader shader = Shader.Find("Sprites/Default");
                if (shader == null) shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                lineMaterial = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));
            }

            Texture2D beamTex = CrowSpriteVfxRegistry.Instance != null ? CrowSpriteVfxRegistry.Instance.cyborgBeamTexture : null;
            if (texturedLineMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                texturedLineMaterial = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));
                if (beamTex != null) texturedLineMaterial.mainTexture = beamTex;
            }
            else if (beamTex != null && texturedLineMaterial.mainTexture != beamTex)
            {
                texturedLineMaterial.mainTexture = beamTex;
            }

            if (spriteMaterial == null)
            {
                Shader shader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
                if (shader == null) shader = Shader.Find("Sprites/Default");
                spriteMaterial = new Material(shader != null ? shader : Shader.Find("Hidden/Internal-Colored"));
            }

            EnsureIndicatorChild("DashSlash_RangeCircle", circleSegments, 0.085f, true, texturedLineMaterial, ref rangeCircleObj, ref rangeCircleRenderer);
            if (rangeCircleRenderer != null)
            {
                rangeCircleRenderer.textureMode = LineTextureMode.Tile;
                rangeCircleRenderer.textureScale = new Vector2(1.4f, 1f);
            }

            EnsureIndicatorChild("DashSlash_AimLine", 2, 0.14f, false, texturedLineMaterial, ref aimLineObj, ref aimLineRenderer);
            if (aimLineRenderer != null)
            {
                aimLineRenderer.textureMode = LineTextureMode.Tile;
                aimLineRenderer.textureScale = new Vector2(1.8f, 1f);
            }

            EnsureRangeTicks();
            EnsureTargetBracket();
        }

        private void EnsureRangeTicks()
        {
            if (rangeCircleObj == null || rangeTickRenderers != null) return;
            rangeTickRenderers = new LineRenderer[4];
            for (int i = 0; i < 4; i++)
            {
                string tName = $"DashSlash_ScopeTick_{i}";
                Transform existing = rangeCircleObj.transform.Find(tName);
                GameObject obj = existing != null ? existing.gameObject : new GameObject(tName);
                obj.transform.SetParent(rangeCircleObj.transform, false);
                LineRenderer lr = obj.GetComponent<LineRenderer>();
                if (lr == null) lr = obj.AddComponent<LineRenderer>();
                ConfigureLineRenderer(lr, 0.055f, currentAccentColor, false, lineMaterial);
                lr.positionCount = 2;
                lr.sortingOrder = 32;
                rangeTickRenderers[i] = lr;
            }
        }

        private void EnsureTargetBracket()
        {
            // Adopt any legacy single-reticle child into slot 0, and pool additional brackets on demand.
            if (bracketPool.Count == 0)
            {
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = transform.GetChild(i);
                    if (child.name == "DashSlash_TargetReticle" || child.name.StartsWith("DashSlash_TargetReticle_"))
                    {
                        ConfigureBracketObject(child.gameObject);
                        var sr = child.GetComponent<SpriteRenderer>();
                        bracketPool.Add(new LockBracketSlot { Root = child.gameObject, Renderer = sr });
                    }
                }
            }

            if (bracketPool.Count == 0)
            {
                GetOrCreateBracketSlot(0);
            }
            else
            {
                Sprite bracketSprite = CrowSpriteVfxRegistry.Instance != null ? CrowSpriteVfxRegistry.Instance.dashLockBracket : null;
                for (int i = 0; i < bracketPool.Count; i++)
                {
                    var slot = bracketPool[i];
                    if (slot.Renderer == null) continue;
                    if (bracketSprite != null) slot.Renderer.sprite = bracketSprite;
                    slot.Renderer.sharedMaterial = spriteMaterial;
                }
            }
        }

        private void ConfigureBracketObject(GameObject obj)
        {
            LineRenderer legacyLr = obj.GetComponent<LineRenderer>();
            if (legacyLr != null) legacyLr.enabled = false;

            SpriteRenderer sr = obj.GetComponent<SpriteRenderer>();
            if (sr == null) sr = obj.AddComponent<SpriteRenderer>();

            if (CrowSpriteVfxRegistry.Instance != null && CrowSpriteVfxRegistry.Instance.dashLockBracket != null)
            {
                sr.sprite = CrowSpriteVfxRegistry.Instance.dashLockBracket;
            }
            sr.sharedMaterial = spriteMaterial;
            sr.sortingOrder = 58;
            sr.color = currentAccentColor;

            EnsureKillMarkRenderer(obj);
            obj.SetActive(false);
        }

        private SpriteRenderer EnsureKillMarkRenderer(GameObject bracketObj)
        {
            Transform legacy = bracketObj.transform.Find("KillCrossMark");
            if (legacy != null) Destroy(legacy.gameObject);

            Transform existing = bracketObj.transform.Find("KillCutLine");
            GameObject markObj = existing != null ? existing.gameObject : new GameObject("KillCutLine");
            if (markObj.transform.parent != bracketObj.transform)
            {
                markObj.transform.SetParent(bracketObj.transform, false);
            }
            markObj.transform.localPosition = new Vector3(0f, 0f, -0.02f);
            markObj.transform.localRotation = Quaternion.identity;
            markObj.transform.localScale = Vector3.one;

            SpriteRenderer markSr = markObj.GetComponent<SpriteRenderer>();
            if (markSr == null) markSr = markObj.AddComponent<SpriteRenderer>();
            markSr.sprite = GetOrCreateKatanaCutLineSprite();
            markSr.sharedMaterial = spriteMaterial;
            markSr.sortingOrder = 61;
            markSr.color = Color.white;
            markSr.enabled = false;
            return markSr;
        }

        private static Sprite GetOrCreateKatanaCutLineSprite()
        {
            if (s_KatanaCutLineSprite != null) return s_KatanaCutLineSprite;

            const int Width = 56;
            const int Height = 14;
            Texture2D tex = new Texture2D(Width, Height, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.wrapMode = TextureWrapMode.Clamp;

            Color32 clear = new Color32(0, 0, 0, 0);
            Color32 shadow = new Color32(22, 2, 10, 200);
            Color32 crimson = new Color32(255, 28, 52, 255);
            Color32 hotCore = new Color32(255, 238, 242, 255);
            Color32[] pixels = new Color32[Width * Height];
            for (int i = 0; i < pixels.Length; i++) pixels[i] = clear;

            float cy = (Height - 1) * 0.5f;
            float cx = (Width - 1) * 0.5f;

            for (int y = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    float nx = Mathf.Abs(x - cx) / (Width * 0.5f); // 0 at center, 1 at tips
                    float dy = Mathf.Abs(y - cy);
                    float dx = Mathf.Abs(x - cx);

                    // Crisp katana pinpoint glint at exact center
                    bool isCenterGlint = (dx <= 0.6f && dy <= 4.2f) || (dx <= 1.5f && dy <= 2.2f);

                    float bladeHalfThickness = Mathf.Lerp(1.35f, 0.28f, Mathf.Pow(nx, 0.85f));
                    float coreHalfThickness = Mathf.Lerp(0.75f, 0.0f, Mathf.Clamp01(nx / 0.78f));

                    if (dy <= bladeHalfThickness + 1.0f || (dx <= 1.6f && dy <= 5.0f))
                    {
                        pixels[y * Width + x] = shadow;
                    }
                    if (dy <= bladeHalfThickness || isCenterGlint)
                    {
                        pixels[y * Width + x] = crimson;
                    }
                    if ((nx < 0.78f && dy <= coreHalfThickness) || (dx <= 0.6f && dy <= 2.6f))
                    {
                        pixels[y * Width + x] = hotCore;
                    }
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            s_KatanaCutLineSprite = Sprite.Create(tex, new Rect(0, 0, Width, Height), new Vector2(0.5f, 0.5f), 34f);
            return s_KatanaCutLineSprite;
        }

        private LockBracketSlot GetOrCreateBracketSlot(int index)
        {
            Sprite bracketSprite = CrowSpriteVfxRegistry.Instance != null ? CrowSpriteVfxRegistry.Instance.dashLockBracket : null;
            while (bracketPool.Count <= index)
            {
                int slotIndex = bracketPool.Count;
                string name = slotIndex == 0 ? "DashSlash_TargetReticle" : $"DashSlash_TargetReticle_{slotIndex}";
                Transform existing = transform.Find(name);
                GameObject obj = existing != null ? existing.gameObject : new GameObject(name);
                obj.transform.SetParent(transform, false);
                ConfigureBracketObject(obj);
                bracketPool.Add(new LockBracketSlot
                {
                    Root = obj,
                    Renderer = obj.GetComponent<SpriteRenderer>(),
                    KillMarkRenderer = EnsureKillMarkRenderer(obj)
                });
            }

            LockBracketSlot slot = bracketPool[index];
            if (slot.Renderer != null)
            {
                if (bracketSprite != null) slot.Renderer.sprite = bracketSprite;
                slot.Renderer.sharedMaterial = spriteMaterial;
            }
            if (slot.KillMarkRenderer == null && slot.Root != null)
            {
                slot.KillMarkRenderer = EnsureKillMarkRenderer(slot.Root);
            }
            return slot;
        }

        private void EnsureIndicatorChild(string childName, int positionCount, float width, bool loop, Material mat, ref GameObject obj, ref LineRenderer lr)
        {
            if (obj == null)
            {
                GameObject existing = null;
                for (int i = transform.childCount - 1; i >= 0; i--)
                {
                    Transform child = transform.GetChild(i);
                    if (child.name == childName)
                    {
                        if (existing == null) existing = child.gameObject;
                        else Destroy(child.gameObject);
                    }
                }

                obj = existing != null ? existing : new GameObject(childName);
                obj.transform.SetParent(transform, false);
            }

            if (lr == null)
            {
                lr = obj.GetComponent<LineRenderer>();
                if (lr == null) lr = obj.AddComponent<LineRenderer>();
            }

            ConfigureLineRenderer(lr, width, currentAccentColor, loop, mat);
            lr.positionCount = positionCount;
            obj.SetActive(false);
        }

        private static void ConfigureLineRenderer(LineRenderer lr, float width, Color color, bool loop, Material mat)
        {
            lr.material = mat;
            lr.startWidth = width;
            lr.endWidth = width;
            lr.startColor = color;
            lr.endColor = color;
            lr.loop = loop;
            lr.useWorldSpace = true;
            lr.sortingOrder = 30;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
        }

        public void SetVisible(bool visible)
        {
            EnsureResources();
            if (rangeCircleObj != null) rangeCircleObj.SetActive(visible);
            if (aimLineObj != null) aimLineObj.SetActive(visible);
            if (!visible)
            {
                prevAimLockedIds.Clear();
                currAimLockedIds.Clear();
                aimSnapTimers.Clear();
                for (int i = 0; i < bracketPool.Count; i++)
                {
                    if (bracketPool[i].Root != null) bracketPool[i].Root.SetActive(false);
                }
            }
        }

        public void UpdateAimTargets(Vector2 playerCenter, Vector2 targetPos, float maxRange, bool hasTarget, IReadOnlyList<DashLockTarget> lockTargets, Color visorAccentColor)
        {
            EnsureResources();
            currentAccentColor = visorAccentColor;

            Color circleCol = new Color(visorAccentColor.r, visorAccentColor.g, visorAccentColor.b, 0.44f);
            Color tickCol = new Color(visorAccentColor.r, visorAccentColor.g, visorAccentColor.b, 0.88f);
            Color aimStartCol = Color.Lerp(visorAccentColor, Color.white, hasTarget ? 0.35f : 0.15f);
            aimStartCol.a = hasTarget ? 0.98f : 0.88f;
            Color aimEndCol = new Color(visorAccentColor.r, visorAccentColor.g, visorAccentColor.b, hasTarget ? 1.0f : 0.82f);

            // 1. Cyborg HUD Range Ring + 4 Cardinal Scope Ticks (synced to protagonist visor color)
            if (rangeCircleObj != null && rangeCircleRenderer != null)
            {
                if (!rangeCircleObj.activeSelf) rangeCircleObj.SetActive(true);
                rangeCircleRenderer.startColor = circleCol;
                rangeCircleRenderer.endColor = circleCol;
                float angleStep = 360f / circleSegments;
                for (int i = 0; i < circleSegments; i++)
                {
                    float rad = Mathf.Deg2Rad * (i * angleStep);
                    Vector3 pt = new Vector3(playerCenter.x + Mathf.Cos(rad) * maxRange, playerCenter.y + Mathf.Sin(rad) * maxRange, -0.1f);
                    rangeCircleRenderer.SetPosition(i, pt);
                }

                if (rangeTickRenderers != null)
                {
                    float spinDeg = Time.unscaledTime * 18f;
                    for (int i = 0; i < rangeTickRenderers.Length; i++)
                    {
                        var tick = rangeTickRenderers[i];
                        if (tick == null) continue;
                        tick.startColor = tickCol;
                        tick.endColor = tickCol;
                        float rad = Mathf.Deg2Rad * (spinDeg + i * 90f);
                        Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                        Vector2 p0 = playerCenter + dir * (maxRange - 0.18f);
                        Vector2 p1 = playerCenter + dir * (maxRange + 0.18f);
                        tick.SetPosition(0, new Vector3(p0.x, p0.y, -0.12f));
                        tick.SetPosition(1, new Vector3(p1.x, p1.y, -0.12f));
                    }
                }
            }

            // 2. Cyborg Segmented Telemetry Aim Beam (synced to visor color)
            if (aimLineObj != null && aimLineRenderer != null)
            {
                if (!aimLineObj.activeSelf) aimLineObj.SetActive(true);
                aimLineRenderer.SetPosition(0, new Vector3(playerCenter.x, playerCenter.y, -0.15f));
                aimLineRenderer.SetPosition(1, new Vector3(targetPos.x, targetPos.y, -0.15f));
                aimLineRenderer.startColor = aimStartCol;
                aimLineRenderer.endColor = aimEndCol;
            }

            // 3. Cyborg Enemy Lock-On Brackets for ALL enemies within DashSlash range
            //    + Katana Bisect Cut Line for enemies that WILL DIE on cast
            currAimLockedIds.Clear();
            int targetCount = lockTargets != null ? lockTargets.Count : 0;
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            Color killCrimson = new Color(1.0f, 0.12f, 0.22f, 1.0f);
            Vector2 aimDelta = targetPos - playerCenter;
            float aimAngleDeg = aimDelta.sqrMagnitude > 0.0001f
                ? Mathf.Atan2(aimDelta.y, aimDelta.x) * Mathf.Rad2Deg
                : 0f;
            float bisectTiltDeg = (aimDelta.x < 0f) ? 20f : -20f;
            float cutLineAngleDeg = aimAngleDeg + bisectTiltDeg;

            for (int i = 0; i < targetCount; i++)
            {
                DashLockTarget t = lockTargets[i];
                LockBracketSlot slot = GetOrCreateBracketSlot(i);
                if (slot.Root == null || slot.Renderer == null) continue;

                if (!slot.Root.activeSelf) slot.Root.SetActive(true);
                slot.Root.transform.position = new Vector3(t.Position.x, t.Position.y, -0.22f);

                if (t.IsOnAimLine)
                {
                    currAimLockedIds.Add(t.EntityId);
                    float snapTimer;
                    if (!prevAimLockedIds.Contains(t.EntityId))
                    {
                        snapTimer = 0.14f;
                    }
                    else
                    {
                        aimSnapTimers.TryGetValue(t.EntityId, out snapTimer);
                        snapTimer = Mathf.Max(0f, snapTimer - dt);
                    }
                    aimSnapTimers[t.EntityId] = snapTimer;

                    float snapT = snapTimer / 0.14f;

                    if (t.WillDieOnCast)
                    {
                        float killPulse = 1.0f + 0.03f * Mathf.Sin(now * 18f);
                        float scale = Mathf.Lerp(1.06f, 1.32f, snapT) * killPulse;
                        slot.Root.transform.localScale = new Vector3(scale, scale, 1f);
                        slot.Root.transform.rotation = Quaternion.identity;

                        Color bracketCol = Color.Lerp(killCrimson, Color.white, snapT * 0.35f);
                        bracketCol.a = 0.96f;
                        slot.Renderer.color = bracketCol;
                        slot.Renderer.sortingOrder = 60;

                        if (slot.KillMarkRenderer != null)
                        {
                            slot.KillMarkRenderer.enabled = true;
                            float gleam = 0.88f + 0.12f * Mathf.Sin(now * 22f);
                            slot.KillMarkRenderer.color = new Color(1f, gleam, gleam, 1f);
                            float lenScale = Mathf.Lerp(1.0f, 1.24f, snapT);
                            float thinScale = Mathf.Lerp(0.95f, 1.15f, snapT);
                            slot.KillMarkRenderer.transform.localScale = new Vector3(lenScale, thinScale, 1f);
                            slot.KillMarkRenderer.transform.rotation = Quaternion.Euler(0f, 0f, cutLineAngleDeg);
                        }
                    }
                    else
                    {
                        float pulse = 1.0f + 0.06f * Mathf.Sin(now * 16f);
                        float scale = Mathf.Lerp(1.16f, 1.48f, snapT) * pulse;
                        slot.Root.transform.localScale = new Vector3(scale, scale, 1f);
                        slot.Root.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 4f) * 8f);

                        Color bracketCol = Color.Lerp(visorAccentColor, Color.white, 0.25f + snapT * 0.45f);
                        bracketCol.a = 0.96f;
                        slot.Renderer.color = bracketCol;
                        slot.Renderer.sortingOrder = 59;

                        if (slot.KillMarkRenderer != null) slot.KillMarkRenderer.enabled = false;
                    }
                }
                else
                {
                    float pulse = 1.0f + 0.035f * Mathf.Sin(now * 10f);
                    float scale = 1.02f * pulse;
                    slot.Root.transform.localScale = new Vector3(scale, scale, 1f);
                    slot.Root.transform.rotation = Quaternion.identity;

                    Color bracketCol = visorAccentColor;
                    bracketCol.a = 0.80f;
                    slot.Renderer.color = bracketCol;
                    slot.Renderer.sortingOrder = 58;

                    if (slot.KillMarkRenderer != null) slot.KillMarkRenderer.enabled = false;
                }
            }

            if (aimSnapTimers.Count > 0)
            {
                staleTimerKeys.Clear();
                foreach (var kv in aimSnapTimers)
                {
                    if (!currAimLockedIds.Contains(kv.Key)) staleTimerKeys.Add(kv.Key);
                }
                for (int i = 0; i < staleTimerKeys.Count; i++)
                {
                    aimSnapTimers.Remove(staleTimerKeys[i]);
                }
            }

            HashSet<int> tmp = prevAimLockedIds;
            prevAimLockedIds = currAimLockedIds;
            currAimLockedIds = tmp;

            for (int i = targetCount; i < bracketPool.Count; i++)
            {
                if (bracketPool[i].Root != null && bracketPool[i].Root.activeSelf)
                {
                    bracketPool[i].Root.SetActive(false);
                }
            }
        }

        public void UpdateAim(Vector2 playerCenter, Vector2 targetPos, float maxRange, bool hasTarget, Vector2 targetEnemyPos, Color visorAccentColor)
        {
            singleTargetScratch.Clear();
            if (hasTarget)
            {
                singleTargetScratch.Add(new DashLockTarget
                {
                    EntityId = 0,
                    Position = targetEnemyPos,
                    IsOnAimLine = true,
                    WillDieOnCast = true
                });
            }
            UpdateAimTargets(playerCenter, targetPos, maxRange, hasTarget, singleTargetScratch, visorAccentColor);
        }

        public void UpdateAim(Vector2 playerCenter, Vector2 targetPos, float maxRange, bool hasTarget, Vector2 targetEnemyPos)
        {
            UpdateAim(playerCenter, targetPos, maxRange, hasTarget, targetEnemyPos, currentAccentColor);
        }

        private void OnDestroy()
        {
            if (rangeCircleObj != null) Destroy(rangeCircleObj);
            if (aimLineObj != null) Destroy(aimLineObj);
            for (int i = 0; i < bracketPool.Count; i++)
            {
                if (bracketPool[i].Root != null) Destroy(bracketPool[i].Root);
            }
            bracketPool.Clear();
            if (lineMaterial != null) Destroy(lineMaterial);
            if (texturedLineMaterial != null) Destroy(texturedLineMaterial);
            if (spriteMaterial != null) Destroy(spriteMaterial);
        }
    }
}
