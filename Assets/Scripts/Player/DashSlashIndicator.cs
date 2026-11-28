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
    }

    public class DashSlashIndicator : MonoBehaviour
    {
        private sealed class LockBracketSlot
        {
            public GameObject Root;
            public SpriteRenderer Renderer;
        }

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
            obj.SetActive(false);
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
                    Renderer = obj.GetComponent<SpriteRenderer>()
                });
            }

            LockBracketSlot slot = bracketPool[index];
            if (slot.Renderer != null)
            {
                if (bracketSprite != null) slot.Renderer.sprite = bracketSprite;
                slot.Renderer.sharedMaterial = spriteMaterial;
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
            currAimLockedIds.Clear();
            int targetCount = lockTargets != null ? lockTargets.Count : 0;
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;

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
                    float pulse = 1.0f + 0.06f * Mathf.Sin(now * 16f);
                    float scale = Mathf.Lerp(1.18f, 1.56f, snapT) * pulse;
                    slot.Root.transform.localScale = new Vector3(scale, scale, 1f);
                    slot.Root.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(now * 4f) * 8f);

                    Color bracketCol = Color.Lerp(visorAccentColor, Color.white, 0.25f + snapT * 0.45f);
                    bracketCol.a = 0.98f;
                    slot.Renderer.color = bracketCol;
                    slot.Renderer.sortingOrder = 59;
                }
                else
                {
                    float pulse = 1.0f + 0.035f * Mathf.Sin(now * 10f);
                    float scale = 1.02f * pulse;
                    slot.Root.transform.localScale = new Vector3(scale, scale, 1f);
                    slot.Root.transform.rotation = Quaternion.identity;

                    Color bracketCol = visorAccentColor;
                    bracketCol.a = 0.82f;
                    slot.Renderer.color = bracketCol;
                    slot.Renderer.sortingOrder = 58;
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
                    IsOnAimLine = true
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
