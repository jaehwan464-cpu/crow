using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crow.Editor
{
    [InitializeOnLoad]
    public static class CrowImportSetup
    {
        private const string TargetFolder = "Assets/Sprites/CROW";
        private const float TargetPixelsPerUnit = 64f;

        static CrowImportSetup()
        {
            EditorApplication.delayCall += RunOnceIfNeeded;
        }

        private static void RunOnceIfNeeded()
        {
            if (EditorApplication.isCompiling || EditorApplication.isUpdating)
            {
                return;
            }

            ApplyImportSettings(forceLog: false);
        }

        [MenuItem("Tools/CROW/Apply CROW Sprite Import Settings")]
        public static void ApplyFromMenu()
        {
            ApplyImportSettings(forceLog: true);
        }

        public static int ApplyImportSettings(bool forceLog = true)
        {
            // Ensure newly generated PNGs on disk are imported before configuring TextureImporter.
            AssetDatabase.Refresh();

            string diskFolder = Path.Combine(Application.dataPath, "Sprites", "CROW");
            if (!Directory.Exists(diskFolder))
            {
                Debug.LogWarning($"[CrowImportSetup] Folder not found: {TargetFolder}");
                return 0;
            }

            string[] allAssetPaths = AssetDatabase.GetAllAssetPaths();
            int updatedCount = 0;

            foreach (string assetPath in allAssetPaths)
            {
                if (!assetPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                string dir = Path.GetDirectoryName(assetPath)?.Replace('\\', '/');
                if (!string.Equals(dir, TargetFolder, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
                if (importer == null)
                {
                    continue;
                }

                bool needsUpdate =
                    importer.textureType != TextureImporterType.Sprite ||
                    importer.spriteImportMode != SpriteImportMode.Single ||
                    !Mathf.Approximately(importer.spritePixelsPerUnit, TargetPixelsPerUnit) ||
                    importer.filterMode != FilterMode.Point ||
                    importer.textureCompression != TextureImporterCompression.Uncompressed;

                if (!needsUpdate)
                {
                    continue;
                }

                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = TargetPixelsPerUnit;
                importer.filterMode = FilterMode.Point;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.SaveAndReimport();
                updatedCount++;
            }

            AssetDatabase.Refresh();

            if (forceLog || updatedCount > 0)
            {
                Debug.Log($"[CrowImportSetup] Updated {updatedCount} PNG import settings in {TargetFolder}.");
            }

            return updatedCount;
        }
    }
}
