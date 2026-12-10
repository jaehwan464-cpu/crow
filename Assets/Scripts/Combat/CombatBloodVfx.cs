using System.Collections.Generic;
using UnityEngine;

namespace CROW.Combat
{
    /// <summary>
    /// 카타나 제로 스타일의 짙은 암적색 방향성 유혈 비산, 바닥/벽 다중 혈흔 궤적, 시체 하단 혈웅덩이를 풀링해 렌더링합니다.
    /// </summary>
    public static class CombatBloodVfx
    {
        private static readonly List<BloodDropletVfx> s_DropletPool = new List<BloodDropletVfx>(128);
        private static readonly List<BloodStainVfx> s_StainPool = new List<BloodStainVfx>(160);
        private static readonly Dictionary<Transform, List<BloodStainVfx>> s_CorpsePools = new Dictionary<Transform, List<BloodStainVfx>>(16);
        private static readonly RaycastHit2D[] s_RayBuf = new RaycastHit2D[8];

        private static Mesh s_QuadMesh;
        private static Material s_SharedMat;

        // 짙은 검붉은 유혈 팔레트 (고채도 형광 빨강 배제, 묵직한 선지/암적색 계통)
        private static readonly Color ColorDarkArterial = new Color(0.56f, 0.025f, 0.055f, 0.98f); // #8F060E
        private static readonly Color ColorDeepCrimson = new Color(0.39f, 0.016f, 0.038f, 0.97f);  // #63040A
        private static readonly Color ColorDarkClot = new Color(0.24f, 0.008f, 0.022f, 0.96f);     // #3D0206
        private static readonly Color ColorPoolOuter = new Color(0.31f, 0.012f, 0.032f, 0.94f);    // #4F0308
        private static readonly Color ColorPoolCore = new Color(0.17f, 0.004f, 0.014f, 0.97f);     // #2B0104

        private const int MaxActiveFloorStains = 140;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetPools()
        {
            s_DropletPool.Clear();
            s_StainPool.Clear();
            s_CorpsePools.Clear();
            s_QuadMesh = null;
            s_SharedMat = null;
        }

        /// <summary>
        /// 타격 방향으로 대량의 짙은 유혈 비말을 분출시킵니다.
        /// </summary>
        public static void SpawnBloodBurst(Vector2 origin, Vector2 hitDirection, LayerMask surfaceMask, int count = 34, Transform ownerCorpse = null)
        {
            if (!Application.isPlaying || count <= 0) return;

            float dirX = Mathf.Abs(hitDirection.x) > 0.05f ? Mathf.Sign(hitDirection.x) : 1f;
            float baseAngleDeg = dirX >= 0f ? 14f : 166f;

            for (int i = 0; i < count; i++)
            {
                bool backSplash = i >= count - 5;
                bool highSpray = !backSplash && (i % 5 == 0);

                float angleDeg;
                float speed;
                if (backSplash)
                {
                    angleDeg = dirX >= 0f ? Random.Range(120f, 168f) : Random.Range(12f, 60f);
                    speed = Random.Range(2.4f, 5.8f);
                }
                else if (highSpray)
                {
                    angleDeg = baseAngleDeg + Random.Range(-15f, 48f) * (dirX >= 0f ? 1f : -1f);
                    speed = Random.Range(7.5f, 16.5f);
                }
                else
                {
                    angleDeg = baseAngleDeg + Random.Range(-30f, 34f);
                    speed = Random.Range(5.2f, 15.2f);
                }

                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 vel = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * speed;

                Color col = PickDarkBloodColor(i);
                float size = Random.Range(0.055f, 0.145f);
                float lifetime = Random.Range(0.48f, 0.95f);

                BloodDropletVfx drop = RentDroplet();
                drop.Launch(origin + Random.insideUnitCircle * 0.14f, vel, size, col, surfaceMask, lifetime, ownerCorpse);
            }
        }

        /// <summary>
        /// 비치명타 1회 피격(가드 파괴 등) 시 사망 연출보다 절제된 소규모 혈흔 비산을 생성합니다.
        /// </summary>
        public static void SpawnWoundSplash(Vector2 origin, Vector2 hitDirection, LayerMask surfaceMask, int count = 8, Transform ownerCorpse = null)
        {
            if (!Application.isPlaying || count <= 0) return;

            float dirX = Mathf.Abs(hitDirection.x) > 0.05f ? Mathf.Sign(hitDirection.x) : 1f;
            float baseAngleDeg = dirX >= 0f ? 18f : 162f;

            for (int i = 0; i < count; i++)
            {
                float angleDeg = baseAngleDeg + Random.Range(-34f, 38f);
                float speed = Random.Range(2.2f, 6.0f);
                float rad = angleDeg * Mathf.Deg2Rad;
                Vector2 vel = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)) * speed;

                Color col = PickDarkBloodColor(i);
                float size = Random.Range(0.038f, 0.076f);
                float lifetime = Random.Range(0.24f, 0.44f);

                BloodDropletVfx drop = RentDroplet();
                drop.Launch(origin + Random.insideUnitCircle * 0.10f, vel, size, col, surfaceMask, lifetime, ownerCorpse);
            }
        }

        /// <summary>
        /// 비행 중 궤적을 따라 떨어지는 2차 핏방울을 생성합니다.
        /// </summary>
        public static void SpawnFlightTrailDrops(Vector2 origin, float dirX, LayerMask surfaceMask, int count = 5, Transform ownerCorpse = null)
        {
            if (!Application.isPlaying || count <= 0) return;

            for (int i = 0; i < count; i++)
            {
                float vx = dirX * Random.Range(1.5f, 6.2f) + Random.Range(-1.0f, 1.0f);
                float vy = Random.Range(0.4f, 3.2f);
                Color col = PickDarkBloodColor(i + 1);
                float size = Random.Range(0.05f, 0.115f);

                BloodDropletVfx drop = RentDroplet();
                drop.Launch(origin + Random.insideUnitCircle * 0.10f, new Vector2(vx, vy), size, col, surfaceMask, Random.Range(0.4f, 0.75f), ownerCorpse);
            }
        }

        /// <summary>
        /// 바닥/벽 표면에 짙은 혈흔 자국을 남깁니다.
        /// </summary>
        public static void SpawnSurfaceStain(Vector2 pos, float width, float height, float zRotDeg, Color color, Transform ownerCorpse = null)
        {
            if (!Application.isPlaying) return;

            BloodStainVfx stain = RentStain();
            stain.Show(pos, new Vector2(width, height), zRotDeg, color, expandDuration: 0.06f, ownerCorpse: ownerCorpse);
        }

        /// <summary>
        /// 쓰러진 시체 아래로 짙게 고이는 2중 혈웅덩이를 생성합니다 (리스폰 시 DespawnCorpsePool로 회수).
        /// </summary>
        public static void SpawnCorpseBloodPool(Transform corpseOwner, float dirX, float groundY)
        {
            if (!Application.isPlaying || corpseOwner == null) return;

            if (s_CorpsePools.TryGetValue(corpseOwner, out List<BloodStainVfx> list) && list.Count > 0)
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null && list[i].gameObject.activeSelf) return;
                }
                list.Clear();
            }
            else if (list == null)
            {
                list = new List<BloodStainVfx>(2);
                s_CorpsePools[corpseOwner] = list;
            }

            Vector2 center = new Vector2(corpseOwner.position.x - dirX * 0.16f, groundY + 0.015f);

            BloodStainVfx outerPool = RentStain();
            outerPool.Show(center, new Vector2(1.32f, 0.095f), 0f, ColorPoolOuter, expandDuration: 0.55f, ownerCorpse: corpseOwner, orderOffsetZ: 0.055f);
            list.Add(outerPool);

            BloodStainVfx corePool = RentStain();
            corePool.Show(center + new Vector2(-dirX * 0.10f, 0.002f), new Vector2(0.84f, 0.065f), 0f, ColorPoolCore, expandDuration: 0.42f, ownerCorpse: corpseOwner, orderOffsetZ: 0.050f);
            list.Add(corePool);
        }

        /// <summary>
        /// 적 리스폰/리셋 시 해당 시체에 종속된 혈웅덩이 및 비산 핏방울/핏자국을 모두 제거합니다.
        /// </summary>
        public static void DespawnCorpsePool(Transform corpseOwner)
        {
            if (corpseOwner == null) return;

            if (s_CorpsePools.TryGetValue(corpseOwner, out List<BloodStainVfx> list))
            {
                for (int i = 0; i < list.Count; i++)
                {
                    if (list[i] != null) list[i].gameObject.SetActive(false);
                }
                s_CorpsePools.Remove(corpseOwner);
            }

            for (int i = 0; i < s_DropletPool.Count; i++)
            {
                BloodDropletVfx d = s_DropletPool[i];
                if (d != null && d.gameObject.activeSelf && d.OwnerCorpse == corpseOwner)
                {
                    d.gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < s_StainPool.Count; i++)
            {
                BloodStainVfx s = s_StainPool[i];
                if (s != null && s.gameObject.activeSelf && s.OwnerCorpse == corpseOwner)
                {
                    s.gameObject.SetActive(false);
                }
            }
        }

        public static void DespawnAll()
        {
            for (int i = 0; i < s_DropletPool.Count; i++)
            {
                if (s_DropletPool[i] != null && s_DropletPool[i].gameObject.activeSelf)
                {
                    s_DropletPool[i].gameObject.SetActive(false);
                }
            }

            for (int i = 0; i < s_StainPool.Count; i++)
            {
                if (s_StainPool[i] != null && s_StainPool[i].gameObject.activeSelf)
                {
                    s_StainPool[i].gameObject.SetActive(false);
                }
            }

            s_CorpsePools.Clear();
        }

        private static Color PickDarkBloodColor(int seed)
        {
            int mod = ((seed % 3) + 3) % 3;
            if (mod == 0) return ColorDarkArterial;
            if (mod == 1) return ColorDeepCrimson;
            return ColorDarkClot;
        }

        private static BloodDropletVfx RentDroplet()
        {
            for (int i = 0; i < s_DropletPool.Count; i++)
            {
                if (s_DropletPool[i] != null && !s_DropletPool[i].gameObject.activeSelf)
                {
                    return s_DropletPool[i];
                }
            }

            GameObject go = CreateQuadObject("BloodDroplet_VFX", out MeshRenderer mr);
            BloodDropletVfx vfx = go.AddComponent<BloodDropletVfx>();
            vfx.CachedRenderer = mr;
            s_DropletPool.Add(vfx);
            return vfx;
        }

        private static BloodStainVfx RentStain()
        {
            int activeNonCorpseCount = 0;
            BloodStainVfx oldestFreeStain = null;

            for (int i = 0; i < s_StainPool.Count; i++)
            {
                BloodStainVfx s = s_StainPool[i];
                if (s == null) continue;
                if (!s.gameObject.activeSelf)
                {
                    return s;
                }
                if (s.OwnerCorpse == null)
                {
                    activeNonCorpseCount++;
                    if (oldestFreeStain == null) oldestFreeStain = s;
                }
            }

            if (activeNonCorpseCount >= MaxActiveFloorStains && oldestFreeStain != null)
            {
                oldestFreeStain.gameObject.SetActive(false);
                return oldestFreeStain;
            }

            GameObject go = CreateQuadObject("BloodStain_VFX", out MeshRenderer mr);
            BloodStainVfx vfx = go.AddComponent<BloodStainVfx>();
            vfx.CachedRenderer = mr;
            s_StainPool.Add(vfx);
            return vfx;
        }

        private static GameObject CreateQuadObject(string name, out MeshRenderer mr)
        {
            GameObject go = new GameObject(name);
            MeshFilter mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = GetOrCreateQuadMesh();

            mr = go.AddComponent<MeshRenderer>();
            if (s_SharedMat == null)
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh != null) s_SharedMat = new Material(sh);
            }
            if (s_SharedMat != null) mr.sharedMaterial = s_SharedMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            return go;
        }

        private static Mesh GetOrCreateQuadMesh()
        {
            if (s_QuadMesh != null) return s_QuadMesh;
            GameObject temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            s_QuadMesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.Destroy(temp);
            return s_QuadMesh;
        }

        internal static void ApplyColor(MeshRenderer mr, MaterialPropertyBlock block, Color c)
        {
            if (mr == null) return;
            block.SetColor("_BaseColor", c);
            block.SetColor("_Color", c);
            mr.SetPropertyBlock(block);
        }

        internal static bool TryRaycastSurface(Vector2 from, Vector2 dir, float dist, LayerMask mask, out RaycastHit2D bestHit)
        {
            bestHit = default;
            int count = Physics2D.RaycastNonAlloc(from, dir, s_RayBuf, dist, mask);
            float minDist = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                RaycastHit2D hit = s_RayBuf[i];
                if (hit.collider == null || hit.collider.isTrigger) continue;
                if (hit.distance < minDist)
                {
                    minDist = hit.distance;
                    bestHit = hit;
                }
            }
            return bestHit.collider != null;
        }
    }

    public class BloodDropletVfx : MonoBehaviour
    {
        public MeshRenderer CachedRenderer { get; set; }
        public Transform OwnerCorpse { get; private set; }
        private MaterialPropertyBlock propBlock;
        private Vector2 velocity;
        private float baseSize;
        private float maxLife;
        private float elapsed;
        private LayerMask surfaceMask;
        private Color baseColor;

        private const float Gravity = 24f;

        public void Launch(Vector2 startPos, Vector2 vel, float size, Color color, LayerMask mask, float duration, Transform ownerCorpse = null)
        {
            OwnerCorpse = ownerCorpse;
            transform.position = new Vector3(startPos.x, startPos.y, -0.15f);
            velocity = vel;
            baseSize = size;
            baseColor = color;
            surfaceMask = mask;
            maxLife = duration;
            elapsed = 0f;

            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            CombatBloodVfx.ApplyColor(CachedRenderer, propBlock, color);
            gameObject.SetActive(true);
            UpdateVisualTransform();
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            elapsed += dt;
            if (elapsed >= maxLife)
            {
                gameObject.SetActive(false);
                return;
            }

            velocity.y -= Gravity * dt;
            Vector2 pos = transform.position;
            Vector2 step = velocity * dt;
            float dist = step.magnitude;

            if (dist > 0.001f && CombatBloodVfx.TryRaycastSurface(pos, step / dist, dist + 0.02f, surfaceMask, out RaycastHit2D hit))
            {
                bool isWall = Mathf.Abs(hit.normal.x) > 0.65f;
                float speedFactor = Mathf.Clamp(velocity.magnitude / 10f, 0.7f, 1.8f);
                float stainW = isWall ? Random.Range(0.055f, 0.09f) : Random.Range(0.22f, 0.56f) * speedFactor;
                float stainH = isWall ? Random.Range(0.20f, 0.48f) * speedFactor : Random.Range(0.045f, 0.075f);
                Vector2 stainPos = hit.point + hit.normal * 0.018f;
                CombatBloodVfx.SpawnSurfaceStain(stainPos, stainW, stainH, 0f, baseColor, OwnerCorpse);

                // 고속 충돌 시 주변에 작은 2차 핏자국 추가
                if (velocity.magnitude > 8.5f && Random.value < 0.45f)
                {
                    Vector2 subOffset = isWall ? new Vector2(0f, Random.Range(-0.18f, 0.14f)) : new Vector2(Mathf.Sign(velocity.x) * Random.Range(0.18f, 0.42f), 0f);
                    CombatBloodVfx.SpawnSurfaceStain(
                        stainPos + subOffset,
                        isWall ? 0.045f : Random.Range(0.10f, 0.24f),
                        isWall ? Random.Range(0.10f, 0.22f) : 0.042f,
                        0f,
                        baseColor,
                        OwnerCorpse);
                }

                gameObject.SetActive(false);
                return;
            }

            Vector2 nextPos = pos + step;
            transform.position = new Vector3(nextPos.x, nextPos.y, -0.15f);
            UpdateVisualTransform();
        }

        private void UpdateVisualTransform()
        {
            float speed = velocity.magnitude;
            float stretch = Mathf.Clamp(1.25f + speed * 0.17f, 1f, 3.0f);
            float fade = Mathf.Clamp01(1f - (elapsed / maxLife) * 0.35f);
            transform.localScale = new Vector3(baseSize * stretch, baseSize * 0.68f, 1f);
            if (velocity.sqrMagnitude > 0.01f)
            {
                float angle = Mathf.Atan2(velocity.y, velocity.x) * Mathf.Rad2Deg;
                transform.rotation = Quaternion.Euler(0f, 0f, angle);
            }
            if (CachedRenderer != null)
            {
                Color c = baseColor;
                c.a *= fade;
                CombatBloodVfx.ApplyColor(CachedRenderer, propBlock, c);
            }
        }
    }

    public class BloodStainVfx : MonoBehaviour
    {
        public MeshRenderer CachedRenderer { get; set; }
        public Transform OwnerCorpse { get; private set; }

        private MaterialPropertyBlock propBlock;
        private Vector2 targetScale;
        private float expandDuration;
        private float elapsed;

        public void Show(Vector2 pos, Vector2 size, float zRotDeg, Color color, float expandDuration, Transform ownerCorpse, float orderOffsetZ = 0.045f)
        {
            OwnerCorpse = ownerCorpse;
            targetScale = size;
            this.expandDuration = Mathf.Max(0.02f, expandDuration);
            elapsed = 0f;

            transform.position = new Vector3(pos.x, pos.y, ownerCorpse != null ? orderOffsetZ : 0.04f);
            transform.rotation = Quaternion.Euler(0f, 0f, zRotDeg);
            transform.localScale = new Vector3(size.x * 0.20f, size.y * 0.65f, 1f);

            if (propBlock == null) propBlock = new MaterialPropertyBlock();
            CombatBloodVfx.ApplyColor(CachedRenderer, propBlock, color);
            gameObject.SetActive(true);
        }

        private void Update()
        {
            if (elapsed >= expandDuration) return;
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / expandDuration);
            float ease = 1f - (1f - t) * (1f - t);
            transform.localScale = new Vector3(
                Mathf.Lerp(targetScale.x * 0.20f, targetScale.x, ease),
                Mathf.Lerp(targetScale.y * 0.65f, targetScale.y, ease),
                1f
            );
        }
    }
}
