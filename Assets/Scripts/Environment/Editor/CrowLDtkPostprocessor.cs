using System.Collections.Generic;
using LDtkUnity;
using LDtkUnity.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.Tilemaps;

namespace CROW.Environment.Editor
{
    /// <summary>
    /// Automatically configures Physics layers, CompositeCollider2D, clean top-edge OneWay EdgeCollider2Ds,
    /// and Tilemap sorting orders whenever Assets/LDtk/CROW_Slum.ldtk is imported or saved in LDtk.
    /// </summary>
    public sealed class CrowLDtkPostprocessor : LDtkPostprocessor
    {
        public override int GetPostprocessOrder() => 5;

        protected override void OnPostprocessLevel(GameObject root, LdtkJson projectJson)
        {
            if (root == null) return;

            int groundLayer = LayerMask.NameToLayer("Ground");
            if (groundLayer < 0) groundLayer = 9;

            var bgChild = root.transform.Find(root.name + "_BgColor");
            if (bgChild != null) Object.DestroyImmediate(bgChild.gameObject);

            ConfigureGroundLayer(root.transform.Find("Ground"), groundLayer);
            ConfigureOneWayPlatformsLayer(root.transform.Find("OneWay_Platforms"), groundLayer);
            ConfigureVisualOnlyTileLayer(root.transform.Find("Buildings_BG"), sortingOrder: -10);
            ConfigureVisualOnlyTileLayer(root.transform.Find("Foreground_Props"), sortingOrder: -2);

            var entitiesRoot = root.transform.Find("Entities");
            if (entitiesRoot != null)
            {
                foreach (Transform ent in entitiesRoot)
                {
                    if (ent.name.StartsWith("PlayerSpawn") || ent.name.StartsWith("StageExit"))
                    {
                        foreach (var sr in ent.GetComponentsInChildren<SpriteRenderer>(true))
                        {
                            sr.enabled = false;
                        }
                    }
                    else if (ent.name.StartsWith("SectorGate"))
                    {
                        // 야외 슬럼 구역은 격벽 대신 카메라·플레이어 구역 잠금으로 분할하므로 격벽 비주얼/콜라이더 제거
                        for (int ci = ent.childCount - 1; ci >= 0; ci--)
                        {
                            Object.DestroyImmediate(ent.GetChild(ci).gameObject);
                        }
                        foreach (var col in ent.GetComponents<BoxCollider2D>())
                        {
                            Object.DestroyImmediate(col);
                        }
                        var door = ent.GetComponent<LockdownDoor>();
                        if (door != null) Object.DestroyImmediate(door);
                    }
                }
            }
        }

        private static void ConfigureGroundLayer(Transform layerRoot, int groundLayer)
        {
            if (layerRoot == null) return;
            layerRoot.gameObject.layer = groundLayer;

            foreach (Transform child in layerRoot)
            {
                bool isIntGridCollider = child.name.StartsWith("IntGrid");
                child.gameObject.layer = isIntGridCollider ? groundLayer : 0;

                var tr = child.GetComponent<TilemapRenderer>();
                if (tr != null) tr.sortingOrder = 0;

                if (!isIntGridCollider)
                {
                    StripColliders(child.gameObject);
                    continue;
                }

                var comp = child.GetComponent<CompositeCollider2D>();
                if (comp != null)
                {
                    comp.geometryType = CompositeCollider2D.GeometryType.Outlines;
                }
            }
        }

        private static void ConfigureOneWayPlatformsLayer(Transform layerRoot, int groundLayer)
        {
            if (layerRoot == null) return;
            layerRoot.gameObject.layer = groundLayer;

            Tilemap intGridTilemap = null;
            foreach (Transform child in layerRoot)
            {
                var tr = child.GetComponent<TilemapRenderer>();
                if (tr != null) tr.sortingOrder = 1;

                if (child.name.StartsWith("IntGrid"))
                {
                    intGridTilemap = child.GetComponent<Tilemap>();
                }
                // Strip the 1.0m thick Tilemap/Composite colliders so players NEVER catch on an invisible underside lip
                StripColliders(child.gameObject);
                child.gameObject.layer = child.name.StartsWith("IntGrid") ? groundLayer : 0;
            }

            if (intGridTilemap == null) return;
            intGridTilemap.CompressBounds();
            BoundsInt cb = intGridTilemap.cellBounds;
            Vector3 cellSize = intGridTilemap.cellSize;

            int stripIdx = 0;
            for (int y = cb.yMin; y < cb.yMax; y++)
            {
                int runStartX = int.MinValue;
                for (int x = cb.xMin; x <= cb.xMax; x++)
                {
                    bool has = x < cb.xMax && intGridTilemap.HasTile(new Vector3Int(x, y, 0));
                    if (has && runStartX == int.MinValue)
                    {
                        runStartX = x;
                    }
                    else if (!has && runStartX != int.MinValue)
                    {
                        CreateOneWayTopEdge(layerRoot, stripIdx++, runStartX, x, y, cellSize, groundLayer);
                        runStartX = int.MinValue;
                    }
                }
            }
        }

        private static void CreateOneWayTopEdge(Transform parent, int index, int xStartCell, int xEndCell, int yCell, Vector3 cellSize, int groundLayer)
        {
            var go = new GameObject($"OneWay_Edge_{index}");
            go.layer = groundLayer;
            go.transform.SetParent(parent, false);

            var edge = go.AddComponent<EdgeCollider2D>();
            edge.usedByEffector = true;
            edge.edgeRadius = 0f;
            float topY = (yCell + 1) * cellSize.y;
            edge.SetPoints(new List<Vector2>
            {
                new Vector2(xStartCell * cellSize.x, topY),
                new Vector2(xEndCell * cellSize.x, topY)
            });

            var eff = go.AddComponent<PlatformEffector2D>();
            eff.useOneWay = true;
            eff.useOneWayGrouping = false;
            eff.surfaceArc = 170f;
            eff.useSideFriction = false;
            eff.useSideBounce = false;
            eff.sideArc = 0f;
            eff.useColliderMask = true;
        }

        private static void ConfigureVisualOnlyTileLayer(Transform layerRoot, int sortingOrder)
        {
            if (layerRoot == null) return;
            foreach (var tr in layerRoot.GetComponentsInChildren<TilemapRenderer>(true))
            {
                tr.sortingOrder = sortingOrder;
            }
            foreach (Transform child in layerRoot)
            {
                StripColliders(child.gameObject);
            }
        }

        private static void StripColliders(GameObject go)
        {
            var eff = go.GetComponent<PlatformEffector2D>();
            if (eff != null) Object.DestroyImmediate(eff);
            var comp = go.GetComponent<CompositeCollider2D>();
            if (comp != null) Object.DestroyImmediate(comp);
            var tmCol = go.GetComponent<TilemapCollider2D>();
            if (tmCol != null) Object.DestroyImmediate(tmCol);
            var rb = go.GetComponent<Rigidbody2D>();
            if (rb != null) Object.DestroyImmediate(rb);
        }
    }
}
