using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class CrowRigAndMotionBaker
    {
        private const string PartsFolder = "Assets/Sprites/CROW";
        private const string SheetsFolder = "Assets/Sprites/CROW/Sheets";
        private const string AnimationsFolder = "Assets/Animations/CROW";
        private const float PixelsPerUnit = 64f;
        private const int FrameSize = 64;

        private struct PartPose
        {
            public float torsoAngle;
            public float torsoOffsetX;
            public float torsoOffsetY;
            public float headAngle;

            // Anatomical 2-stage right arm:
            // rightUpperArmAngle: 0 = straight down (-Y), +90 = horizontal forward (+X), -90 = horizontal back (-X)
            // rightElbowBend: 0 = 100% straight collinear arm, +80 = 80 deg forward bend
            public float rightUpperArmAngle;
            public float rightElbowBend;

            // Anatomical 2-stage left combat arm:
            public float leftUpperArmAngle;
            public float leftElbowBend;

            // Anatomical 2-stage right leg:
            // rightThighAngle: 0 = straight down (-Y), +90 = horizontal forward (+X), -60 = extended back
            // rightKneeBend: 0 = 100% straight collinear leg, -90 = 90 deg knee bend
            public float rightThighAngle;
            public float rightKneeBend;

            // Anatomical 2-stage left leg:
            public float leftThighAngle;
            public float leftKneeBend;

            // Katana world angle (0 = horizontal forward +X, +45 = upward diagonal, +180 = horizontal back -X)
            public float katanaWorldAngle;
        }

        private struct MotionSpec
        {
            public string name;
            public bool isCombat;
            public bool isLoop;
            public bool bakeFromRig;
            public float fps;
            public PartPose[] frames;
        }

        private struct PartPivots
        {
            public Vector2 torso;
            public Vector2 head;

            public Vector2 rightUpperArm;
            public Vector2 rightForearm;
            public Vector2 rightHandGrip;

            public Vector2 leftUpperArm;
            public Vector2 leftForearm;
            public Vector2 leftHandTip;

            public Vector2 rightThigh;
            public Vector2 rightCalf;
            public Vector2 rightAnkle;

            public Vector2 leftThigh;
            public Vector2 leftCalf;
            public Vector2 leftAnkle;

            public Vector2 katana;

            // Measured rest angles (in degrees from straight down -Y, positive = CCW/+X)
            public float restRightUpperArm;
            public float restRightForearm;
            public float restLeftUpperArm;
            public float restLeftForearm;
            public float restRightThigh;
            public float restRightCalf;
            public float restLeftThigh;
            public float restLeftCalf;
        }

        [MenuItem("Tools/CROW/Bake All CROW Motions & Animator")]
        public static void RunAllMenu()
        {
            RunAll();
        }

        [MenuItem("Tools/CROW/Bake CROW_Run Only")]
        public static void BakeRunOnlyMenu()
        {
            BakeRunOnly();
        }

        public static string BakeRunOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            CrowImportSetup.ApplyImportSettings(false);
            PartPivots pivots = ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            MotionSpec[] runSpecs = BuildMotionSpecs().Where(m => m.name == "CROW_Run").ToArray();
            AssetDatabase.Refresh();

            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Run.png"));
            AssetDatabase.Refresh();

            UpdateSingleAnimationClip(runSpecs[0]);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = "[CrowRigAndMotionBaker] Baked CROW_Run.png (384x64, 6 frames), sliced sprites, and updated CROW_Run.anim only.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_Run_Combat & Animator")]
        public static void BakeRunCombatOnlyMenu()
        {
            BakeRunCombatOnly();
        }

        public static string BakeRunCombatOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            CrowImportSetup.ApplyImportSettings(false);
            ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Run_Combat.png"));
            AssetDatabase.Refresh();

            MotionSpec[] motions = BuildMotionSpecs();
            MotionSpec combatRun = motions.First(m => m.name == "CROW_Run_Combat");

            var clips = new Dictionary<string, AnimationClip>();
            foreach (MotionSpec m in motions)
            {
                if (m.name == "CROW_Run_Combat")
                {
                    clips[m.name] = UpdateSingleAnimationClip(combatRun);
                }
                else
                {
                    string animPath = $"{AnimationsFolder}/{m.name}.anim";
                    AnimationClip existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
                    clips[m.name] = existing != null ? existing : UpdateSingleAnimationClip(m);
                }
            }

            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = "[CrowRigAndMotionBaker] Sliced CROW_Run_Combat.png (384x64, 6 frames), updated CROW_Run_Combat.anim (Loop), and wired IsCombat in CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        public static string RunAll()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            CleanupLegacyDashAssets();
            AssetDatabase.Refresh();

            // Ensure all PNGs in Assets/Sprites/CROW have base Sprite/Point/PPU=64 settings
            CrowImportSetup.ApplyImportSettings(false);

            // 1. Compute pixel-bound pivots & anatomical rest angles for all 2-stage parts
            PartPivots pivots = ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            // 2. Define all 9 motions (8 rigged + 1 Python silhouette-synthesized CROW_Roll)
            MotionSpec[] motions = BuildMotionSpecs();

            // 3. Bake rigged motion sprite sheets + Katana ZERO smears/sparks
            BakeAllSheets(motions, pivots);
            AssetDatabase.Refresh();

            // 4. Configure and slice all sheets in Assets/Sprites/CROW/Sheets/ (including CROW_Roll.png)
            ConfigureAndSliceAllSheets();
            AssetDatabase.Refresh();

            // 5. Generate 9 AnimationClips + CROW_Animator.controller (with TriggerRoll)
            GenerateAnimationsAndController(motions);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Completed Katana ZERO v3 overhaul: {motions.Length} sheets sliced, smears/sparks rendered, CROW_Roll integrated with TriggerRoll.";
            Debug.Log(summary);
            return summary;
        }

        private static void CleanupLegacyDashAssets()
        {
            string dashSheetAsset = $"{SheetsFolder}/CROW_Dash.png";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(dashSheetAsset) != null)
            {
                AssetDatabase.DeleteAsset(dashSheetAsset);
            }
            string dashFull = Path.GetFullPath(dashSheetAsset);
            if (File.Exists(dashFull)) File.Delete(dashFull);
            if (File.Exists(dashFull + ".meta")) File.Delete(dashFull + ".meta");

            string dashAnimAsset = $"{AnimationsFolder}/CROW_Dash.anim";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(dashAnimAsset) != null)
            {
                AssetDatabase.DeleteAsset(dashAnimAsset);
            }
            string dashAnimFull = Path.GetFullPath(dashAnimAsset);
            if (File.Exists(dashAnimFull)) File.Delete(dashAnimFull);
            if (File.Exists(dashAnimFull + ".meta")) File.Delete(dashAnimFull + ".meta");
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static Texture2D LoadRawPng(string assetPath)
        {
            string fullPath = Path.GetFullPath(assetPath);
            byte[] bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes, false);
            return tex;
        }

        private static Vector2Int GetOpaqueBoundsY(Color32[] pixels, int w, int h, int xMinFilter = 0, int xMaxFilter = -1)
        {
            if (xMaxFilter < 0) xMaxFilter = w - 1;
            int minY = h, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = xMinFilter; x <= xMaxFilter; x++)
                {
                    if (pixels[y * w + x].a > 0)
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            return new Vector2Int(minY, maxY);
        }

        private static float AverageOpaqueXInRowRange(Color32[] pixels, int w, int h, int yStart, int yEnd, int xMinFilter = 0, int xMaxFilter = -1)
        {
            if (xMaxFilter < 0) xMaxFilter = w - 1;
            yStart = Mathf.Clamp(yStart, 0, h - 1);
            yEnd = Mathf.Clamp(yEnd, 0, h - 1);
            double sumX = 0;
            int count = 0;
            for (int y = yStart; y <= yEnd; y++)
            {
                for (int x = xMinFilter; x <= xMaxFilter; x++)
                {
                    if (pixels[y * w + x].a > 0)
                    {
                        sumX += x + 0.5;
                        count++;
                    }
                }
            }
            return count > 0 ? (float)(sumX / count) : w * 0.5f;
        }

        private static float CalcRestAngleFromDown(Vector2 topPivot, Vector2 bottomJoint)
        {
            Vector2 v = bottomJoint - topPivot;
            // Straight down is (0, -1). Angle from (0, -1) with +X as +90 deg:
            return Mathf.Atan2(v.x, -v.y) * Mathf.Rad2Deg;
        }

        private static PartPivots ComputeAndApplyPartPivots()
        {
            var pivots = new PartPivots();

            // Torso pelvis center pivot (core x in [22..36])
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/Torso_EmptyScabbard.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h, 22, 36);
                float cx = AverageOpaqueXInRowRange(px, w, h, yb.x, yb.x + 2, 22, 36);
                pivots.torso = new Vector2(cx / w, (yb.x + 0.5f) / h);
            }

            // Head neck bottom pivot
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/Head.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float cx = AverageOpaqueXInRowRange(px, w, h, yb.x, yb.x + 1);
                pivots.head = new Vector2(cx / w, (yb.x + 0.5f) / h);
            }

            // Exact Shoulder_XY (22.5, 16.5 top-left -> 22.5, 47.5 bottom-left) and Elbow_XY (19.5, 25.0 top-left -> 19.5, 39.0 bottom-left)
            // traced directly from crow_clean_64.png 64x64 coordinate space so RightUpperArm and RightForearm weld with 0px offset error:
            pivots.rightUpperArm = new Vector2(22.5f / FrameSize, (FrameSize - 16.5f) / FrameSize);
            pivots.rightForearm = new Vector2(19.5f / FrameSize, (FrameSize - 25.0f) / FrameSize);

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/RightForearm.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float hx = AverageOpaqueXInRowRange(px, w, h, yb.x + 2, yb.x + 4);
                pivots.rightHandGrip = new Vector2(hx / w, (yb.x + 3.5f) / h);
            }

            // LeftUpperArm_Combat & LeftForearm_Combat: exact LeftShoulder_XY (35.5, 20.5 -> 35.5, 43.5) and LeftElbow_XY (38.0, 26.5 -> 38.0, 37.5)
            pivots.leftUpperArm = new Vector2(35.5f / FrameSize, (FrameSize - 20.5f) / FrameSize);
            pivots.leftForearm = new Vector2(38.0f / FrameSize, (FrameSize - 26.5f) / FrameSize);

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/LeftForearm_Combat.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float lx = AverageOpaqueXInRowRange(px, w, h, yb.x + 1, yb.x + 3);
                pivots.leftHandTip = new Vector2(lx / w, (yb.x + 2.5f) / h);
            }

            // RightThigh & RightCalf
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/RightThigh.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float hx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.rightThigh = new Vector2(hx / w, (yb.y - 3.0f) / h);
            }

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/RightCalf.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float kx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.rightCalf = new Vector2(kx / w, (yb.y - 3.0f) / h);

                // Measure tibial shaft center above boot toe (yb.x + 5 .. yb.x + 7)
                float ax = AverageOpaqueXInRowRange(px, w, h, yb.x + 5, yb.x + 7);
                pivots.rightAnkle = new Vector2(ax / w, (yb.x + 6.0f) / h);
            }

            // LeftThigh & LeftCalf
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/LeftThigh.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float hx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.leftThigh = new Vector2(hx / w, (yb.y - 3.0f) / h);
            }

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/LeftCalf.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float kx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.leftCalf = new Vector2(kx / w, (yb.y - 3.0f) / h);

                // Measure tibial shaft center above boot toe (yb.x + 5 .. yb.x + 7)
                float ax = AverageOpaqueXInRowRange(px, w, h, yb.x + 5, yb.x + 7);
                pivots.leftAnkle = new Vector2(ax / w, (yb.x + 6.0f) / h);
            }

            // Katana_Drawn (handle grip center pivot right behind tsuba)
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/Katana_Drawn.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                int minX = w;
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        if (px[y * w + x].a > 0) { minX = Mathf.Min(minX, x); break; }
                    }
                    if (minX < w) break;
                }
                int tsubaX = minX + 5;
                for (int x = minX; x < w; x++)
                {
                    int colMinY = h, colMaxY = -1;
                    for (int y = 0; y < h; y++)
                    {
                        if (px[y * w + x].a > 0)
                        {
                            if (y < colMinY) colMinY = y;
                            if (y > colMaxY) colMaxY = y;
                        }
                    }
                    if (colMaxY - colMinY >= 4) { tsubaX = x; break; }
                }
                float handleGripX = Mathf.Max(minX + 1f, tsubaX - 1.5f);
                Vector2Int handleY = GetOpaqueBoundsY(px, w, h, minX, Mathf.Max(minX, tsubaX - 1));
                float handleCenterY = (handleY.x + handleY.y + 1) * 0.5f;
                pivots.katana = new Vector2(handleGripX / w, handleCenterY / h);
            }

            // Compute anatomical rest angles from straight down (-Y)
            pivots.restRightUpperArm = CalcRestAngleFromDown(pivots.rightUpperArm, pivots.rightForearm);
            pivots.restRightForearm = CalcRestAngleFromDown(pivots.rightForearm, pivots.rightHandGrip);
            pivots.restLeftUpperArm = CalcRestAngleFromDown(pivots.leftUpperArm, pivots.leftForearm);
            pivots.restLeftForearm = CalcRestAngleFromDown(pivots.leftForearm, pivots.leftHandTip);
            pivots.restRightThigh = CalcRestAngleFromDown(pivots.rightThigh, pivots.rightCalf);
            pivots.restRightCalf = CalcRestAngleFromDown(pivots.rightCalf, pivots.rightAnkle);
            pivots.restLeftThigh = CalcRestAngleFromDown(pivots.leftThigh, pivots.leftCalf);
            pivots.restLeftCalf = CalcRestAngleFromDown(pivots.leftCalf, pivots.leftAnkle);

            // Apply custom pivots to all single-part sprites
            ApplyPartSpritePivot($"{PartsFolder}/Torso_Katana.png", pivots.torso);
            ApplyPartSpritePivot($"{PartsFolder}/Torso_EmptyScabbard.png", pivots.torso);
            ApplyPartSpritePivot($"{PartsFolder}/Head.png", pivots.head);

            ApplyPartSpritePivot($"{PartsFolder}/RightArm.png", pivots.rightUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/RightUpperArm.png", pivots.rightUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/RightForearm.png", pivots.rightForearm);

            ApplyPartSpritePivot($"{PartsFolder}/LeftArm_Combat.png", pivots.leftUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/LeftUpperArm_Combat.png", pivots.leftUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/LeftForearm_Combat.png", pivots.leftForearm);

            ApplyPartSpritePivot($"{PartsFolder}/RightLeg.png", pivots.rightThigh);
            ApplyPartSpritePivot($"{PartsFolder}/RightThigh.png", pivots.rightThigh);
            ApplyPartSpritePivot($"{PartsFolder}/RightCalf.png", pivots.rightCalf);

            ApplyPartSpritePivot($"{PartsFolder}/LeftLeg.png", pivots.leftThigh);
            ApplyPartSpritePivot($"{PartsFolder}/LeftThigh.png", pivots.leftThigh);
            ApplyPartSpritePivot($"{PartsFolder}/LeftCalf.png", pivots.leftCalf);

            ApplyPartSpritePivot($"{PartsFolder}/Katana_Drawn.png", pivots.katana);

            return pivots;
        }

        private static void ApplyPartSpritePivot(string assetPath, Vector2 pivot)
        {
            string actualPath = ResolveAssetPathCaseInsensitive(assetPath);
            var importer = AssetImporter.GetAtPath(actualPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"TextureImporter not found for {assetPath}");
            }

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            settings.spritePixelsPerUnit = PixelsPerUnit;
            importer.SetTextureSettings(settings);

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static string ResolveAssetPathCaseInsensitive(string assetPath)
        {
            foreach (string p in AssetDatabase.GetAllAssetPaths())
            {
                if (string.Equals(p, assetPath, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return assetPath;
        }

        private static MotionSpec[] BuildMotionSpecs()
        {
            const float px = 1f / PixelsPerUnit;

            return new[]
            {
                // ① CROW_Idle (4 frames, 256x64): Low bent-knee combat ready stance + 1px breath bounce & subtle arm swing loop
                new MotionSpec
                {
                    name = "CROW_Idle",
                    isCombat = false,
                    isLoop = true,
                    bakeFromRig = true,
                    fps = 6f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -8f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 8f,
                            rightThighAngle = 26f, rightKneeBend = -42f,
                            leftThighAngle = -18f, leftKneeBend = -22f,
                            rightUpperArmAngle = 4f, rightElbowBend = 34f
                        },
                        new PartPose
                        {
                            torsoAngle = -9f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 9f,
                            rightThighAngle = 30f, rightKneeBend = -48f,
                            leftThighAngle = -20f, leftKneeBend = -26f,
                            rightUpperArmAngle = 10f, rightElbowBend = 40f
                        },
                        new PartPose
                        {
                            torsoAngle = -10f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 10f,
                            rightThighAngle = 32f, rightKneeBend = -52f,
                            leftThighAngle = -22f, leftKneeBend = -30f,
                            rightUpperArmAngle = 16f, rightElbowBend = 44f
                        },
                        new PartPose
                        {
                            torsoAngle = -9f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 9f,
                            rightThighAngle = 28f, rightKneeBend = -46f,
                            leftThighAngle = -19f, leftKneeBend = -24f,
                            rightUpperArmAngle = 10f, rightElbowBend = 38f
                        }
                    }
                },

                // ② CROW_Run (6 frames, 384x64):
                // Welded Shoulder_XY & Elbow_XY with rhythmic torso pumping (16° -> 19° -> 13°)
                // and 6-frame opposite-phase sprint arm swing (-48/+32, -26/+52, +4/+72, -2/+68, -28/+48, -44/+35)
                new MotionSpec
                {
                    name = "CROW_Run",
                    isCombat = false,
                    isLoop = true,
                    bakeFromRig = false,
                    fps = 12f,
                    frames = new[]
                    {
                        // F1 (R-Strike, 착지): Torso 16°, Head -12°, 어깨 -48°, 팔꿈치 +32°
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 12f,
                            rightThighAngle = 35f, rightKneeBend = -15f,
                            leftThighAngle = -30f, leftKneeBend = -20f,
                            rightUpperArmAngle = -48f, rightElbowBend = 32f
                        },
                        // F2 (R-Pass, 침강): Torso 19°, Head -14°, 어깨 -26°, 팔꿈치 +52°
                        new PartPose
                        {
                            torsoAngle = -19f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 14f,
                            rightThighAngle = -5f, rightKneeBend = -10f,
                            leftThighAngle = 45f, leftKneeBend = -75f,
                            rightUpperArmAngle = -26f, rightElbowBend = 52f
                        },
                        // F3 (R-Push, 도약): Torso 13°, Head -10°, 어깨 +4°, 팔꿈치 +72°
                        new PartPose
                        {
                            torsoAngle = -13f, torsoOffsetX = 0f, torsoOffsetY = 2f * px, headAngle = 10f,
                            rightThighAngle = -40f, rightKneeBend = -15f,
                            leftThighAngle = 40f, leftKneeBend = -35f,
                            rightUpperArmAngle = 4f, rightElbowBend = 72f
                        },
                        // F4 (L-Strike, 착지): Torso 16°, Head -12°, 어깨 -2°, 팔꿈치 +68°
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 12f,
                            rightThighAngle = -30f, rightKneeBend = -20f,
                            leftThighAngle = 35f, leftKneeBend = -15f,
                            rightUpperArmAngle = -2f, rightElbowBend = 68f
                        },
                        // F5 (L-Pass, 침강): Torso 19°, Head -14°, 어깨 -28°, 팔꿈치 +48°
                        new PartPose
                        {
                            torsoAngle = -19f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 14f,
                            rightThighAngle = 45f, rightKneeBend = -75f,
                            leftThighAngle = -5f, leftKneeBend = -10f,
                            rightUpperArmAngle = -28f, rightElbowBend = 48f
                        },
                        // F6 (L-Push, 도약): Torso 13°, Head -10°, 어깨 -44°, 팔꿈치 +35°
                        new PartPose
                        {
                            torsoAngle = -13f, torsoOffsetX = 0f, torsoOffsetY = 2f * px, headAngle = 10f,
                            rightThighAngle = 40f, rightKneeBend = -35f,
                            leftThighAngle = -40f, leftKneeBend = -15f,
                            rightUpperArmAngle = -44f, rightElbowBend = 35f
                        }
                    }
                },

                // ②-B CROW_Run_Combat (6 frames, 384x64):
                // Identical lower body & torso/head pumping rhythm to CROW_Run v6,
                // switched to Torso_EmptyScabbard + welded LeftArm balance swing + trailing Katana_Drawn
                new MotionSpec
                {
                    name = "CROW_Run_Combat",
                    isCombat = true,
                    isLoop = true,
                    bakeFromRig = false,
                    fps = 12f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 12f,
                            rightThighAngle = 35f, rightKneeBend = -15f,
                            leftThighAngle = -30f, leftKneeBend = -20f,
                            rightUpperArmAngle = -42f, rightElbowBend = 24f,
                            leftUpperArmAngle = 12f, leftElbowBend = 58f,
                            katanaWorldAngle = -140f
                        },
                        new PartPose
                        {
                            torsoAngle = -19f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 14f,
                            rightThighAngle = -5f, rightKneeBend = -10f,
                            leftThighAngle = 45f, leftKneeBend = -75f,
                            rightUpperArmAngle = -36f, rightElbowBend = 30f,
                            leftUpperArmAngle = -10f, leftElbowBend = 42f,
                            katanaWorldAngle = -145f
                        },
                        new PartPose
                        {
                            torsoAngle = -13f, torsoOffsetX = 0f, torsoOffsetY = 2f * px, headAngle = 10f,
                            rightThighAngle = -40f, rightKneeBend = -15f,
                            leftThighAngle = 40f, leftKneeBend = -35f,
                            rightUpperArmAngle = -48f, rightElbowBend = 18f,
                            leftUpperArmAngle = -28f, leftElbowBend = 28f,
                            katanaWorldAngle = -136f
                        },
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 12f,
                            rightThighAngle = -30f, rightKneeBend = -20f,
                            leftThighAngle = 35f, leftKneeBend = -15f,
                            rightUpperArmAngle = -42f, rightElbowBend = 24f,
                            leftUpperArmAngle = -24f, leftElbowBend = 32f,
                            katanaWorldAngle = -140f
                        },
                        new PartPose
                        {
                            torsoAngle = -19f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 14f,
                            rightThighAngle = 45f, rightKneeBend = -75f,
                            leftThighAngle = -5f, leftKneeBend = -10f,
                            rightUpperArmAngle = -36f, rightElbowBend = 30f,
                            leftUpperArmAngle = -6f, leftElbowBend = 48f,
                            katanaWorldAngle = -145f
                        },
                        new PartPose
                        {
                            torsoAngle = -13f, torsoOffsetX = 0f, torsoOffsetY = 2f * px, headAngle = 10f,
                            rightThighAngle = 40f, rightKneeBend = -35f,
                            leftThighAngle = -40f, leftKneeBend = -15f,
                            rightUpperArmAngle = -48f, rightElbowBend = 18f,
                            leftUpperArmAngle = 15f, leftElbowBend = 62f,
                            katanaWorldAngle = -136f
                        }
                    }
                },

                // ③ CROW_Jump (2 frames, 128x64): F0 vertical stretched launch push-off, F1 compact mid-air both knees tucked tightly to chest
                new MotionSpec
                {
                    name = "CROW_Jump",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 8f,
                    frames = new[]
                    {
                        // F0: Pushing off ground and stretching vertically upward
                        new PartPose
                        {
                            torsoAngle = -6f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 4f,
                            rightThighAngle = 10f, rightKneeBend = -8f,
                            leftThighAngle = -14f, leftKneeBend = -6f,
                            rightUpperArmAngle = 62f, rightElbowBend = 42f
                        },
                        // F1: Compact mid-air tuck with both knees pulled tightly to chest
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = 1f * px, headAngle = 12f,
                            rightThighAngle = 86f, rightKneeBend = -116f,
                            leftThighAngle = 72f, leftKneeBend = -110f,
                            rightUpperArmAngle = 36f, rightElbowBend = 78f
                        }
                    }
                },

                // ④ CROW_Fall (2 frames, 128x64): Front knee slightly bent, back leg extended downward in descending balance pose + F1 subtle shift
                new MotionSpec
                {
                    name = "CROW_Fall",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 8f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = 6f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = -10f,
                            rightThighAngle = 52f, rightKneeBend = -74f,
                            leftThighAngle = -12f, leftKneeBend = -10f,
                            rightUpperArmAngle = -36f, rightElbowBend = 32f
                        },
                        new PartPose
                        {
                            torsoAngle = 9f, torsoOffsetX = 0f, torsoOffsetY = 1f * px, headAngle = -12f,
                            rightThighAngle = 58f, rightKneeBend = -82f,
                            leftThighAngle = -16f, leftKneeBend = -16f,
                            rightUpperArmAngle = -44f, rightElbowBend = 40f
                        }
                    }
                },

                // ⑤ CROW_Roll (4 frames, 256x64): Generated via Python pixel silhouette synthesis (Tools/generate_roll_and_katana_v3.py)
                new MotionSpec
                {
                    name = "CROW_Roll",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 14f,
                    frames = new PartPose[4]
                },

                // ⑥ CROW_Slash_1 (3 frames, 192x64 - Katana ZERO Horizontal Flash):
                // F0: Instant explosive horizontal slash! Front knee 90 deg, back leg straight, torso -32 deg,
                // UpperArm + Forearm extended 100% straight horizontally (+90 deg, 0 deg elbow bend) + Katana at hand tip + fan smear
                // F1: Wide lunge maintained, thinner smear trail
                // F2: Low combat stance maintained with blade aimed low forward
                new MotionSpec
                {
                    name = "CROW_Slash_1",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 15f,
                    frames = new[]
                    {
                        // F0: Instant wide-lunge horizontal slash + white-core/cyan fan smear
                        new PartPose
                        {
                            torsoAngle = -32f, torsoOffsetX = -5f * px, torsoOffsetY = -4f * px, headAngle = 24f,
                            rightThighAngle = -54f, rightKneeBend = 0f,
                            leftThighAngle = 78f, leftKneeBend = -88f,
                            rightUpperArmAngle = 90f, rightElbowBend = 0f,
                            leftUpperArmAngle = -48f, leftElbowBend = 20f,
                            katanaWorldAngle = 0f
                        },
                        // F1: Wide lunge maintained, blade settles slightly with thinning smear arc
                        new PartPose
                        {
                            torsoAngle = -28f, torsoOffsetX = -5f * px, torsoOffsetY = -4f * px, headAngle = 20f,
                            rightThighAngle = -52f, rightKneeBend = -4f,
                            leftThighAngle = 74f, leftKneeBend = -84f,
                            rightUpperArmAngle = 82f, rightElbowBend = 4f,
                            leftUpperArmAngle = -38f, leftElbowBend = 25f,
                            katanaWorldAngle = -6f
                        },
                        // F2: Low combat stance recovery holding sword aimed low forward
                        new PartPose
                        {
                            torsoAngle = -20f, torsoOffsetX = -4f * px, torsoOffsetY = -3f * px, headAngle = 15f,
                            rightThighAngle = -42f, rightKneeBend = -18f,
                            leftThighAngle = 58f, leftKneeBend = -70f,
                            rightUpperArmAngle = 68f, rightElbowBend = 12f,
                            leftUpperArmAngle = -24f, leftElbowBend = 30f,
                            katanaWorldAngle = -15f
                        }
                    }
                },

                // ⑦ CROW_Slash_2 (3 frames, 192x64 - Katana ZERO Upward 45 deg Diagonal Slash):
                // F0: Instant explosive upward 45 deg slash with UpperArm + Forearm extended straight + upward cyan crescent smear
                // F1: Extended upward diagonal follow-through as smear dissipates
                // F2: Elastic knee-bent low combat stance landing
                new MotionSpec
                {
                    name = "CROW_Slash_2",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 15f,
                    frames = new[]
                    {
                        // F0: Explosive upward 45 deg slash with straight extended arm + upward crescent smear
                        new PartPose
                        {
                            torsoAngle = -18f, torsoOffsetX = -4f * px, torsoOffsetY = -5f * px, headAngle = 14f,
                            rightThighAngle = 68f, rightKneeBend = -78f,
                            leftThighAngle = -48f, leftKneeBend = -4f,
                            rightUpperArmAngle = 114f, rightElbowBend = 0f,
                            leftUpperArmAngle = -42f, leftElbowBend = 25f,
                            katanaWorldAngle = 35f
                        },
                        // F1: Upward diagonal follow-through with dissipating crescent smear
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = -4f * px, torsoOffsetY = -5f * px, headAngle = 12f,
                            rightThighAngle = 64f, rightKneeBend = -74f,
                            leftThighAngle = -46f, leftKneeBend = -8f,
                            rightUpperArmAngle = 116f, rightElbowBend = 4f,
                            leftUpperArmAngle = -36f, leftElbowBend = 28f,
                            katanaWorldAngle = 38f
                        },
                        // F2: Elastic low combat stance landing
                        new PartPose
                        {
                            torsoAngle = -22f, torsoOffsetX = -4f * px, torsoOffsetY = -4f * px, headAngle = 16f,
                            rightThighAngle = 60f, rightKneeBend = -74f,
                            leftThighAngle = -38f, leftKneeBend = -22f,
                            rightUpperArmAngle = 82f, rightElbowBend = 14f,
                            leftUpperArmAngle = -22f, leftElbowBend = 32f,
                            katanaWorldAngle = 10f
                        }
                    }
                },

                // ⑧ CROW_Dash_Slash (3 frames, 192x64 - Katana ZERO Piercing Iaido Blitz):
                // F0: Ultra-low near-horizontal body blitzing forward + full-width cyan laser slash trail
                // F1: Post-pierce low crouched lunge with katana extended long behind back
                // F2: Low knee-bent combat stance recovery
                new MotionSpec
                {
                    name = "CROW_Dash_Slash",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 16f,
                    frames = new[]
                    {
                        // F0: Ultra-low horizontal blitz + full-screen cyan laser slash line
                        new PartPose
                        {
                            torsoAngle = -38f, torsoOffsetX = -2f * px, torsoOffsetY = -4f * px, headAngle = 30f,
                            rightThighAngle = -54f, rightKneeBend = 0f,
                            leftThighAngle = 80f, leftKneeBend = -92f,
                            rightUpperArmAngle = 90f, rightElbowBend = 0f,
                            leftUpperArmAngle = -52f, leftElbowBend = 20f,
                            katanaWorldAngle = 0f
                        },
                        // F1: Post-pierce low lunge with straight arm & katana extended behind back
                        new PartPose
                        {
                            torsoAngle = -34f, torsoOffsetX = 6f * px, torsoOffsetY = -4f * px, headAngle = 26f,
                            rightThighAngle = -50f, rightKneeBend = 0f,
                            leftThighAngle = 72f, leftKneeBend = -86f,
                            rightUpperArmAngle = -82f, rightElbowBend = 0f,
                            leftUpperArmAngle = 52f, leftElbowBend = 30f,
                            katanaWorldAngle = 175f
                        },
                        // F2: Low knee-bent combat recovery stance
                        new PartPose
                        {
                            torsoAngle = -24f, torsoOffsetX = -4f * px, torsoOffsetY = -4f * px, headAngle = 18f,
                            rightThighAngle = -42f, rightKneeBend = -16f,
                            leftThighAngle = 62f, leftKneeBend = -74f,
                            rightUpperArmAngle = 74f, rightElbowBend = 14f,
                            leftUpperArmAngle = -20f, leftElbowBend = 35f,
                            katanaWorldAngle = -12f
                        }
                    }
                },

                // ⑨ CROW_Parry (2 frames, 128x64 - Katana ZERO Deflect + Blade Spark):
                // F0: Deep knee-bent horse stance thrusting katana diagonally forward-up + bright white/cyan starburst spark at blade center
                // F1: Deflect knockback recoil pushing torso slightly back
                new MotionSpec
                {
                    name = "CROW_Parry",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 10f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -14f, torsoOffsetX = -3f * px, torsoOffsetY = -4f * px, headAngle = 10f,
                            rightThighAngle = 60f, rightKneeBend = -74f,
                            leftThighAngle = -36f, leftKneeBend = -38f,
                            rightUpperArmAngle = 92f, rightElbowBend = 10f,
                            leftUpperArmAngle = 82f, leftElbowBend = 16f,
                            katanaWorldAngle = 54f
                        },
                        new PartPose
                        {
                            torsoAngle = -6f, torsoOffsetX = -6f * px, torsoOffsetY = -5f * px, headAngle = 4f,
                            rightThighAngle = 66f, rightKneeBend = -82f,
                            leftThighAngle = -42f, leftKneeBend = -48f,
                            rightUpperArmAngle = 84f, rightElbowBend = 16f,
                            leftUpperArmAngle = 74f, leftElbowBend = 22f,
                            katanaWorldAngle = 60f
                        }
                    }
                }
            };
        }

        private static Sprite LoadPartSprite(string fileName)
        {
            string p = ResolveAssetPathCaseInsensitive($"{PartsFolder}/{fileName}");
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
            if (sp == null)
                throw new InvalidOperationException($"Failed to load Sprite at {p}");
            return sp;
        }

        private static void SetPixelSafe(Color32[] pixels, int x, int y, Color32 c)
        {
            if (x >= 0 && x < FrameSize && y >= 0 && y < FrameSize)
            {
                pixels[y * FrameSize + x] = c;
            }
        }

        private static void ApplyKatanaZeroSmearOrSpark(string motionName, int frameIdx, Color32[] framePixels, float gripX, float gripY, float katanaWorldAngle)
        {
            var whiteCore = new Color32(235, 252, 255, 255);
            var cyanBright = new Color32(40, 244, 255, 255);
            var cyanMid = new Color32(53, 236, 250, 255);
            var cyanDeep = new Color32(36, 91, 130, 255);

            float rad = katanaWorldAngle * Mathf.Deg2Rad;
            float tipX = gripX + 16.5f * Mathf.Cos(rad);
            float tipY = gripY + 16.5f * Mathf.Sin(rad);
            float midX = gripX + 9.0f * Mathf.Cos(rad);
            float midY = gripY + 9.0f * Mathf.Sin(rad);

            if (motionName == "CROW_Slash_1")
            {
                if (frameIdx == 0)
                {
                    // Sharp white-core + cyan-edge fan/crescent slash smear centered so its outer rim passes right through (tipX, tipY)
                    float rOuter = 18.0f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.5f));
                    int arcCy = Mathf.RoundToInt(tipY);
                    for (int dy = -13; dy <= 13; dy++)
                    {
                        for (int dx = 4; dx <= 20; dx++)
                        {
                            int px = arcCx + dx;
                            int py = arcCy + dy;
                            if (px < 1 || px > 62 || py < 1 || py > 62) continue;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                            if (ang >= -36f && ang <= 36f)
                            {
                                float normAng = Mathf.Abs(ang) / 36f;
                                float thickness = Mathf.Lerp(6.4f, 1.3f, normAng);
                                if (r <= rOuter && r >= rOuter - thickness)
                                {
                                    float edgeDist = rOuter - r;
                                    if (edgeDist <= 1.4f && normAng < 0.72f)
                                        SetPixelSafe(framePixels, px, py, whiteCore);
                                    else if (edgeDist <= 2.9f)
                                        SetPixelSafe(framePixels, px, py, cyanBright);
                                    else if (edgeDist <= 4.5f)
                                        SetPixelSafe(framePixels, px, py, cyanMid);
                                    else
                                        SetPixelSafe(framePixels, px, py, cyanDeep);
                                }
                            }
                        }
                    }
                }
                else if (frameIdx == 1)
                {
                    float rOuter = 17.5f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.0f));
                    int arcCy = Mathf.RoundToInt(tipY + 1f);
                    for (int deg = -28; deg <= 28; deg += 2)
                    {
                        float a = deg * Mathf.Deg2Rad;
                        int px = Mathf.Clamp(Mathf.RoundToInt(arcCx + rOuter * Mathf.Cos(a)), 1, 62);
                        int py = Mathf.Clamp(Mathf.RoundToInt(arcCy + rOuter * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px, py, Mathf.Abs(deg) < 12 ? cyanBright : cyanMid);
                        int px2 = Mathf.Clamp(Mathf.RoundToInt(arcCx + (rOuter - 1f) * Mathf.Cos(a)), 1, 62);
                        int py2 = Mathf.Clamp(Mathf.RoundToInt(arcCy + (rOuter - 1f) * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px2, py2, cyanDeep);
                    }
                }
            }
            else if (motionName == "CROW_Slash_2")
            {
                if (frameIdx == 0)
                {
                    // Upward-sweeping cyan crescent smear centered around the shoulder/hand so the crescent wraps right into (tipX, tipY)
                    float rOuter = 19.5f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.5f) * Mathf.Cos(rad));
                    int arcCy = Mathf.RoundToInt(tipY - (rOuter - 1.5f) * Mathf.Sin(rad));
                    for (int dy = -12; dy <= 22; dy++)
                    {
                        for (int dx = 2; dx <= 22; dx++)
                        {
                            int px = arcCx + dx;
                            int py = arcCy + dy;
                            if (px < 1 || px > 62 || py < 1 || py > 62) continue;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                            if (ang >= -20f && ang <= 58f)
                            {
                                float normAng = Mathf.Abs(ang - 24f) / 42f;
                                float thickness = Mathf.Lerp(5.8f, 1.3f, Mathf.Clamp01(normAng));
                                if (r <= rOuter && r >= rOuter - thickness)
                                {
                                    float edgeDist = rOuter - r;
                                    if (edgeDist <= 1.4f && normAng < 0.72f)
                                        SetPixelSafe(framePixels, px, py, whiteCore);
                                    else if (edgeDist <= 2.8f)
                                        SetPixelSafe(framePixels, px, py, cyanBright);
                                    else if (edgeDist <= 4.3f)
                                        SetPixelSafe(framePixels, px, py, cyanMid);
                                    else
                                        SetPixelSafe(framePixels, px, py, cyanDeep);
                                }
                            }
                        }
                    }
                }
                else if (frameIdx == 1)
                {
                    float rOuter = 19.5f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.5f) * Mathf.Cos(rad));
                    int arcCy = Mathf.RoundToInt(tipY - (rOuter - 1.5f) * Mathf.Sin(rad));
                    for (int deg = 4; deg <= 56; deg += 3)
                    {
                        float a = deg * Mathf.Deg2Rad;
                        int px = Mathf.Clamp(Mathf.RoundToInt(arcCx + rOuter * Mathf.Cos(a)), 1, 62);
                        int py = Mathf.Clamp(Mathf.RoundToInt(arcCy + rOuter * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px, py, deg > 24 ? cyanBright : cyanMid);
                        int px2 = Mathf.Clamp(Mathf.RoundToInt(arcCx + (rOuter - 1f) * Mathf.Cos(a)), 1, 62);
                        int py2 = Mathf.Clamp(Mathf.RoundToInt(arcCy + (rOuter - 1f) * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px2, py2, cyanDeep);
                    }
                }
            }
            else if (motionName == "CROW_Dash_Slash")
            {
                int laserY = Mathf.Clamp(Mathf.RoundToInt(gripY), 6, 58);
                if (frameIdx == 0)
                {
                    // Full-width horizontal cyan + white-core laser slash trail aligned with the katana blade
                    for (int x = 2; x <= 61; x++)
                    {
                        SetPixelSafe(framePixels, x, laserY, whiteCore);
                        if (x >= 6 && x <= 60)
                        {
                            SetPixelSafe(framePixels, x, laserY + 1, cyanBright);
                            SetPixelSafe(framePixels, x, laserY - 1, cyanBright);
                        }
                        if (x >= 14 && x <= 57 && x % 2 == 0)
                        {
                            SetPixelSafe(framePixels, x, laserY + 2, cyanDeep);
                            SetPixelSafe(framePixels, x, laserY - 2, cyanDeep);
                        }
                    }
                    int flareX = Mathf.Clamp(Mathf.RoundToInt(tipX), 48, 59);
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        SetPixelSafe(framePixels, flareX, laserY + dy, Mathf.Abs(dy) <= 1 ? whiteCore : cyanBright);
                    }
                }
                else if (frameIdx == 1)
                {
                    for (int x = 3; x <= 59; x++)
                    {
                        if (x % 3 != 0)
                            SetPixelSafe(framePixels, x, laserY, x > 30 ? cyanBright : cyanMid);
                        if (x % 4 == 0)
                            SetPixelSafe(framePixels, x, laserY + 1, cyanDeep);
                    }
                }
            }
            else if (motionName == "CROW_Parry")
            {
                int sx = Mathf.Clamp(Mathf.RoundToInt(midX), 8, 55);
                int sy = Mathf.Clamp(Mathf.RoundToInt(midY), 8, 55);
                if (frameIdx == 0)
                {
                    // Bright white-core & cyan starburst spark centered directly on the raised diagonal katana blade
                    for (int r = -6; r <= 6; r++)
                    {
                        SetPixelSafe(framePixels, sx + r, sy, Mathf.Abs(r) <= 2 ? whiteCore : cyanBright);
                        SetPixelSafe(framePixels, sx, sy + r, Mathf.Abs(r) <= 2 ? whiteCore : cyanBright);
                    }
                    for (int r = -4; r <= 4; r++)
                    {
                        SetPixelSafe(framePixels, sx + r, sy + r, Mathf.Abs(r) <= 2 ? whiteCore : cyanMid);
                        SetPixelSafe(framePixels, sx + r, sy - r, Mathf.Abs(r) <= 2 ? whiteCore : cyanMid);
                    }
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            if (Mathf.Abs(dx) <= 1 && Mathf.Abs(dy) <= 1)
                                SetPixelSafe(framePixels, sx + dx, sy + dy, whiteCore);
                            else if (Mathf.Abs(dx) + Mathf.Abs(dy) <= 3)
                                SetPixelSafe(framePixels, sx + dx, sy + dy, cyanBright);
                        }
                    }
                }
                else if (frameIdx == 1)
                {
                    int[,] pts = { { -4, 3 }, { 4, 4 }, { 5, -2 }, { -3, -4 }, { 0, 5 }, { 3, 0 } };
                    for (int i = 0; i < pts.GetLength(0); i++)
                    {
                        SetPixelSafe(framePixels, sx + pts[i, 0], sy + pts[i, 1], i < 3 ? cyanBright : cyanMid);
                    }
                }
            }
        }

        private static void BakeAllSheets(MotionSpec[] motions, PartPivots pivots)
        {
            Shader unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            var spriteMat = new Material(unlitShader);

            Scene previewScene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(FrameSize, FrameSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                filterMode = FilterMode.Point,
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            rt.Create();

            Camera cam = null;
            try
            {
                var camGo = new GameObject("BakeCamera");
                SceneManager.MoveGameObjectToScene(camGo, previewScene);
                cam = camGo.AddComponent<Camera>();
                cam.scene = previewScene;
                cam.orthographic = true;
                cam.orthographicSize = 0.5f;
                cam.aspect = 1.0f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.nearClipPlane = -10f;
                cam.farClipPlane = 10f;
                cam.allowMSAA = false;
                cam.allowHDR = false;
                cam.targetTexture = rt;
                camGo.transform.position = new Vector3(0.5f - pivots.torso.x, 0.5f - pivots.torso.y, -5f);

                var urpData = camGo.GetComponent<UniversalAdditionalCameraData>();
                if (urpData == null) urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderPostProcessing = false;
                urpData.antialiasing = AntialiasingMode.None;
                urpData.renderShadows = false;
                urpData.requiresColorOption = CameraOverrideOption.Off;
                urpData.requiresDepthOption = CameraOverrideOption.Off;

                var rigRoot = new GameObject("CROW_Rig");
                SceneManager.MoveGameObjectToScene(rigRoot, previewScene);
                rigRoot.transform.position = Vector3.zero;

                SpriteRenderer CreatePartNode(string nodeName, string spriteFile, Transform parent, Vector3 localPos, int sortingOrder)
                {
                    var go = new GameObject(nodeName);
                    if (parent != null)
                        go.transform.SetParent(parent, false);
                    else
                        SceneManager.MoveGameObjectToScene(go, previewScene);
                    go.transform.localPosition = localPos;
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = LoadPartSprite(spriteFile);
                    sr.sharedMaterial = spriteMat;
                    sr.sortingOrder = sortingOrder;
                    return sr;
                }

                var torsoPivotGo = new GameObject("Torso");
                torsoPivotGo.transform.SetParent(rigRoot.transform, false);
                torsoPivotGo.transform.localPosition = Vector3.zero;

                var torsoKatanaSR = CreatePartNode("Torso_Katana", "Torso_Katana.png", torsoPivotGo.transform, Vector3.zero, 2);
                var torsoEmptySR = CreatePartNode("Torso_EmptyScabbard", "Torso_EmptyScabbard.png", torsoPivotGo.transform, Vector3.zero, 2);

                var headSR = CreatePartNode("Head", "Head.png", torsoPivotGo.transform,
                    new Vector3(pivots.head.x - pivots.torso.x, pivots.head.y - pivots.torso.y, 0f), 3);

                // Right 2-stage arm: Torso -> RightUpperArm -> RightForearm -> Katana_Drawn
                var rightUpperArmSR = CreatePartNode("RightUpperArm", "RightUpperArm.png", torsoPivotGo.transform,
                    new Vector3(pivots.rightUpperArm.x - pivots.torso.x, pivots.rightUpperArm.y - pivots.torso.y, 0f), 5);

                var rightForearmSR = CreatePartNode("RightForearm", "RightForearm.png", rightUpperArmSR.transform,
                    new Vector3(pivots.rightForearm.x - pivots.rightUpperArm.x, pivots.rightForearm.y - pivots.rightUpperArm.y, 0f), 5);

                var katanaSR = CreatePartNode("Katana_Drawn", "Katana_Drawn.png", rightForearmSR.transform,
                    new Vector3(pivots.rightHandGrip.x - pivots.rightForearm.x, pivots.rightHandGrip.y - pivots.rightForearm.y, 0f), 6);

                // Left 2-stage combat arm: Torso -> LeftUpperArm_Combat -> LeftForearm_Combat
                var leftUpperArmSR = CreatePartNode("LeftUpperArm_Combat", "LeftUpperArm_Combat.png", torsoPivotGo.transform,
                    new Vector3(pivots.leftUpperArm.x - pivots.torso.x, pivots.leftUpperArm.y - pivots.torso.y, 0f), 0);

                var leftForearmSR = CreatePartNode("LeftForearm_Combat", "LeftForearm_Combat.png", leftUpperArmSR.transform,
                    new Vector3(pivots.leftForearm.x - pivots.leftUpperArm.x, pivots.leftForearm.y - pivots.leftUpperArm.y, 0f), 0);

                // Right 2-stage leg: Torso -> RightThigh -> RightCalf
                var rightThighSR = CreatePartNode("RightThigh", "RightThigh.png", torsoPivotGo.transform,
                    new Vector3(pivots.rightThigh.x - pivots.torso.x, pivots.rightThigh.y - pivots.torso.y, 0f), 4);

                var rightCalfSR = CreatePartNode("RightCalf", "RightCalf.png", rightThighSR.transform,
                    new Vector3(pivots.rightCalf.x - pivots.rightThigh.x, pivots.rightCalf.y - pivots.rightThigh.y, 0f), 4);

                // Left 2-stage leg: Torso -> LeftThigh -> LeftCalf
                var leftThighSR = CreatePartNode("LeftThigh", "LeftThigh.png", torsoPivotGo.transform,
                    new Vector3(pivots.leftThigh.x - pivots.torso.x, pivots.leftThigh.y - pivots.torso.y, 0f), 1);

                var leftCalfSR = CreatePartNode("LeftCalf", "LeftCalf.png", leftThighSR.transform,
                    new Vector3(pivots.leftCalf.x - pivots.leftThigh.x, pivots.leftCalf.y - pivots.leftThigh.y, 0f), 1);

                var frameTex = new Texture2D(FrameSize, FrameSize, TextureFormat.RGBA32, false);
                try
                {
                    foreach (MotionSpec motion in motions)
                    {
                        if (!motion.bakeFromRig)
                            continue;

                        int count = motion.frames.Length;
                        var sheetTex = new Texture2D(count * FrameSize, FrameSize, TextureFormat.RGBA32, false);
                        Color32[] sheetPixels = new Color32[count * FrameSize * FrameSize];

                        torsoKatanaSR.gameObject.SetActive(!motion.isCombat);
                        torsoEmptySR.gameObject.SetActive(motion.isCombat);
                        leftUpperArmSR.gameObject.SetActive(motion.isCombat);
                        katanaSR.gameObject.SetActive(motion.isCombat);

                        // For CROW_Run, align both hip sockets at the central pelvis axis so F1-F3 and F4-F6 are 100% symmetric
                        if (motion.name == "CROW_Run")
                        {
                            float hipY = (pivots.rightThigh.y + pivots.leftThigh.y) * 0.5f - pivots.torso.y + (1.5f / PixelsPerUnit);
                            rightThighSR.transform.localPosition = new Vector3(0f, hipY, 0f);
                            leftThighSR.transform.localPosition = new Vector3(0f, hipY, 0f);
                        }
                        else
                        {
                            rightThighSR.transform.localPosition = new Vector3(pivots.rightThigh.x - pivots.torso.x, pivots.rightThigh.y - pivots.torso.y, 0f);
                            leftThighSR.transform.localPosition = new Vector3(pivots.leftThigh.x - pivots.torso.x, pivots.leftThigh.y - pivots.torso.y, 0f);
                        }

                        for (int f = 0; f < count; f++)
                        {
                            PartPose p = motion.frames[f];
                            torsoPivotGo.transform.localPosition = new Vector3(p.torsoOffsetX, p.torsoOffsetY, 0f);
                            torsoPivotGo.transform.localRotation = Quaternion.Euler(0f, 0f, p.torsoAngle);

                            // For CROW_Run, apply symmetric pelvic axial rotation so the forward-driving knee projects cleanly ahead of the standing leg
                            if (motion.name == "CROW_Run")
                            {
                                float baseHipY = (pivots.rightThigh.y + pivots.leftThigh.y) * 0.5f - pivots.torso.y + (2.5f / PixelsPerUnit);
                                float rHipDx = Mathf.Clamp(p.rightThighAngle / 18f, -1.5f, 2.5f) / PixelsPerUnit;
                                float lHipDx = Mathf.Clamp(p.leftThighAngle / 18f, -1.5f, 2.5f) / PixelsPerUnit;
                                float rHipDy = (p.rightThighAngle > 38f ? 1.5f : 0f) / PixelsPerUnit;
                                float lHipDy = (p.leftThighAngle > 38f ? 1.5f : 0f) / PixelsPerUnit;
                                rightThighSR.transform.localPosition = new Vector3(rHipDx, baseHipY + rHipDy, 0f);
                                leftThighSR.transform.localPosition = new Vector3(lHipDx, baseHipY + lHipDy, 0f);
                            }

                            headSR.transform.localRotation = Quaternion.Euler(0f, 0f, p.headAngle);

                            // Calibrated anatomical 2-stage arms (0 deg bend = 100% straight collinear arm!)
                            rightUpperArmSR.transform.rotation = Quaternion.Euler(0f, 0f, p.rightUpperArmAngle - pivots.restRightUpperArm);
                            rightForearmSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.rightUpperArmAngle + p.rightElbowBend) - pivots.restRightForearm);

                            leftUpperArmSR.transform.rotation = Quaternion.Euler(0f, 0f, p.leftUpperArmAngle - pivots.restLeftUpperArm);
                            leftForearmSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.leftUpperArmAngle + p.leftElbowBend) - pivots.restLeftForearm);

                            // Katana blade orientation in world space locked to right hand tip
                            katanaSR.transform.rotation = Quaternion.Euler(0f, 0f, p.katanaWorldAngle);

                            // Calibrated anatomical 2-stage legs (0 deg bend = 100% straight collinear leg!)
                            rightThighSR.transform.rotation = Quaternion.Euler(0f, 0f, p.rightThighAngle - pivots.restRightThigh);
                            rightCalfSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.rightThighAngle + p.rightKneeBend) - pivots.restRightCalf);

                            leftThighSR.transform.rotation = Quaternion.Euler(0f, 0f, p.leftThighAngle - pivots.restLeftThigh);
                            leftCalfSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.leftThighAngle + p.leftKneeBend) - pivots.restLeftCalf);

                            RenderTexture prev = RenderTexture.active;
                            RenderTexture.active = rt;
                            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                            cam.Render();
                            frameTex.ReadPixels(new Rect(0, 0, FrameSize, FrameSize), 0, 0, false);
                            frameTex.Apply(false);
                            RenderTexture.active = prev;

                            Color32[] framePixels = frameTex.GetPixels32();

                            // Overlay Katana ZERO pixel-art smears and sparks for combat sheets
                            if (motion.isCombat)
                            {
                                Vector3 gripVp = cam.WorldToViewportPoint(katanaSR.transform.position);
                                float gripX = gripVp.x * FrameSize;
                                float gripY = gripVp.y * FrameSize;
                                ApplyKatanaZeroSmearOrSpark(motion.name, f, framePixels, gripX, gripY, p.katanaWorldAngle);
                            }

                            for (int y = 0; y < FrameSize; y++)
                            {
                                int dstRowOffset = y * (count * FrameSize) + f * FrameSize;
                                int srcRowOffset = y * FrameSize;
                                Array.Copy(framePixels, srcRowOffset, sheetPixels, dstRowOffset, FrameSize);
                            }
                        }

                        sheetTex.SetPixels32(sheetPixels);
                        sheetTex.Apply(false);
                        byte[] pngBytes = sheetTex.EncodeToPNG();
                        UnityEngine.Object.DestroyImmediate(sheetTex);

                        string outPath = Path.GetFullPath($"{SheetsFolder}/{motion.name}.png");
                        File.WriteAllBytes(outPath, pngBytes);
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(frameTex);
                }
            }
            finally
            {
                if (cam != null)
                {
                    cam.targetTexture = null;
                }
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(spriteMat);
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

        private static void ConfigureAndSliceAllSheets()
        {
            string[] sheetFiles = Directory.GetFiles(Path.GetFullPath(SheetsFolder), "*.png", SearchOption.TopDirectoryOnly);
            foreach (string fullFile in sheetFiles)
            {
                ConfigureAndSliceSheetFile(fullFile);
            }
        }

        private static void ConfigureAndSliceSheetFile(string fullFile)
        {
            string fileName = Path.GetFileName(fullFile);
            if (fileName.StartsWith("preview_", StringComparison.OrdinalIgnoreCase))
                return;

            string assetPath = ResolveAssetPathCaseInsensitive($"{SheetsFolder}/{fileName}");
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            int texW, texH;
            using (var texTmp = new DisposableTexture(LoadRawPng(assetPath)))
            {
                texW = texTmp.tex.width;
                texH = texTmp.tex.height;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            if (dataProvider != null)
            {
                dataProvider.InitSpriteEditorDataProvider();
                int frameCount = Mathf.Max(1, texW / FrameSize);
                string baseName = Path.GetFileNameWithoutExtension(fileName);
                var rects = new SpriteRect[frameCount];
                for (int i = 0; i < frameCount; i++)
                {
                    rects[i] = new SpriteRect
                    {
                        name = $"{baseName}_{i}",
                        spriteID = GUID.Generate(),
                        rect = new Rect(i * FrameSize, 0, FrameSize, Mathf.Min(FrameSize, texH)),
                        alignment = SpriteAlignment.Center,
                        pivot = new Vector2(0.5f, 0.5f)
                    };
                }
                dataProvider.SetSpriteRects(rects);
                dataProvider.Apply();
                importer.SaveAndReimport();
            }
        }

        private static AnimationClip UpdateSingleAnimationClip(MotionSpec motion)
        {
            string sheetPath = ResolveAssetPathCaseInsensitive($"{SheetsFolder}/{motion.name}.png");
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(sheetPath)
                .OfType<Sprite>()
                .OrderBy(s =>
                {
                    int idx = s.name.LastIndexOf('_');
                    return (idx >= 0 && int.TryParse(s.name.Substring(idx + 1), out int n)) ? n : 0;
                })
                .ToArray();

            if (sprites.Length == 0)
                throw new InvalidOperationException($"No sliced sprites found in {sheetPath}");

            string clipPath = $"{AnimationsFolder}/{motion.name}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.frameRate = motion.fps;
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            float step = 1f / motion.fps;

            var keyframes = new ObjectReferenceKeyframe[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe { time = i * step, value = sprites[i] };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            AnimationClipSettings clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            clipSettings.loopTime = motion.isLoop;
            AnimationUtility.SetAnimationClipSettings(clip, clipSettings);

            EditorUtility.SetDirty(clip);
            return clip;
        }

        private readonly struct DisposableTexture : IDisposable
        {
            public readonly Texture2D tex;
            public DisposableTexture(Texture2D t) { tex = t; }
            public void Dispose() { if (tex != null) UnityEngine.Object.DestroyImmediate(tex); }
        }

        private static void GenerateAnimationsAndController(MotionSpec[] motions)
        {
            var clips = new Dictionary<string, AnimationClip>();

            foreach (MotionSpec motion in motions)
            {
                clips[motion.name] = UpdateSingleAnimationClip(motion);
            }

            BuildOrUpdateAnimatorController(clips);
        }

        private static void BuildOrUpdateAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            string controllerPath = $"{AnimationsFolder}/CROW_Animator.controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            {
                AssetDatabase.DeleteAsset(controllerPath);
            }

            var controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);

            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsGrounded", AnimatorControllerParameterType.Bool);
            controller.AddParameter("VelocityY", AnimatorControllerParameterType.Float);
            controller.AddParameter("IsCombat", AnimatorControllerParameterType.Bool);
            controller.AddParameter("TriggerRoll", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("SlashIndex", AnimatorControllerParameterType.Int);
            controller.AddParameter("TriggerSlash", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TriggerDashSlash", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("TriggerParry", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            AnimatorState AddState(string stateName, string clipName, Vector3 pos)
            {
                AnimatorState st = sm.AddState(stateName, pos);
                st.motion = clips[clipName];
                return st;
            }

            var stIdle = AddState("Idle", "CROW_Idle", new Vector3(260, 0, 0));
            var stRun = AddState("Run", "CROW_Run", new Vector3(520, -40, 0));
            var stRunCombat = AddState("Run_Combat", "CROW_Run_Combat", new Vector3(520, 60, 0));
            var stJump = AddState("Jump", "CROW_Jump", new Vector3(260, -140, 0));
            var stFall = AddState("Fall", "CROW_Fall", new Vector3(520, -140, 0));
            var stRoll = AddState("Roll", "CROW_Roll", new Vector3(260, 140, 0));
            var stSlash1 = AddState("Slash_1", "CROW_Slash_1", new Vector3(-40, 120, 0));
            var stSlash2 = AddState("Slash_2", "CROW_Slash_2", new Vector3(-40, 200, 0));
            var stDashSlash = AddState("Dash_Slash", "CROW_Dash_Slash", new Vector3(-40, 280, 0));
            var stParry = AddState("Parry", "CROW_Parry", new Vector3(-40, 360, 0));

            sm.defaultState = stIdle;

            AnimatorStateTransition AddImmediateTransition(AnimatorState from, AnimatorState to)
            {
                var t = from.AddTransition(to);
                t.hasExitTime = false;
                t.duration = 0f;
                t.exitTime = 0f;
                return t;
            }

            AnimatorStateTransition AddAnyImmediateTransition(AnimatorState to)
            {
                var t = sm.AddAnyStateTransition(to);
                t.hasExitTime = false;
                t.duration = 0f;
                t.exitTime = 0f;
                t.canTransitionToSelf = false;
                return t;
            }

            var tIdleToRun = AddImmediateTransition(stIdle, stRun);
            tIdleToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tIdleToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            tIdleToRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCombat");

            var tIdleToRunCombat = AddImmediateTransition(stIdle, stRunCombat);
            tIdleToRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tIdleToRunCombat.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
            tIdleToRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsCombat");

            var tRunToIdle = AddImmediateTransition(stRun, stIdle);
            tRunToIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tRunToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

            var tRunCombatToIdle = AddImmediateTransition(stRunCombat, stIdle);
            tRunCombatToIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tRunCombatToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

            var tRunToRunCombat = AddImmediateTransition(stRun, stRunCombat);
            tRunToRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsCombat");

            var tRunCombatToRun = AddImmediateTransition(stRunCombat, stRun);
            tRunCombatToRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCombat");

            foreach (var src in new[] { stIdle, stRun, stRunCombat })
            {
                var tToJump = AddImmediateTransition(src, stJump);
                tToJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
                tToJump.AddCondition(AnimatorConditionMode.Greater, 0.1f, "VelocityY");

                var tToFall = AddImmediateTransition(src, stFall);
                tToFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
                tToFall.AddCondition(AnimatorConditionMode.Less, -0.1f, "VelocityY");
            }

            var tJumpToFall = AddImmediateTransition(stJump, stFall);
            tJumpToFall.AddCondition(AnimatorConditionMode.Less, 0f, "VelocityY");

            var tFallToJump = AddImmediateTransition(stFall, stJump);
            tFallToJump.AddCondition(AnimatorConditionMode.Greater, 0.1f, "VelocityY");

            foreach (var air in new[] { stJump, stFall })
            {
                var tToIdle = AddImmediateTransition(air, stIdle);
                tToIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                tToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

                var tToRun = AddImmediateTransition(air, stRun);
                tToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                tToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                tToRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCombat");

                var tToRunCombat = AddImmediateTransition(air, stRunCombat);
                tToRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                tToRunCombat.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                tToRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsCombat");
            }

            // TriggerRoll AnyState transition -> Roll
            var tAnyRoll = AddAnyImmediateTransition(stRoll);
            tAnyRoll.AddCondition(AnimatorConditionMode.If, 0f, "TriggerRoll");

            var tSlash1 = AddAnyImmediateTransition(stSlash1);
            tSlash1.AddCondition(AnimatorConditionMode.If, 0f, "TriggerSlash");
            tSlash1.AddCondition(AnimatorConditionMode.Equals, 0f, "SlashIndex");

            var tSlash2 = AddAnyImmediateTransition(stSlash2);
            tSlash2.AddCondition(AnimatorConditionMode.If, 0f, "TriggerSlash");
            tSlash2.AddCondition(AnimatorConditionMode.Equals, 1f, "SlashIndex");

            var tDashSlash = AddAnyImmediateTransition(stDashSlash);
            tDashSlash.AddCondition(AnimatorConditionMode.If, 0f, "TriggerDashSlash");

            var tParry = AddAnyImmediateTransition(stParry);
            tParry.AddCondition(AnimatorConditionMode.If, 0f, "TriggerParry");

            foreach (var act in new[] { stRoll, stSlash1, stSlash2, stDashSlash, stParry })
            {
                var retIdle = act.AddTransition(stIdle);
                retIdle.hasExitTime = true;
                retIdle.exitTime = 1f;
                retIdle.duration = 0f;
                retIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                retIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

                var retRun = act.AddTransition(stRun);
                retRun.hasExitTime = true;
                retRun.exitTime = 1f;
                retRun.duration = 0f;
                retRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                retRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                retRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCombat");

                var retRunCombat = act.AddTransition(stRunCombat);
                retRunCombat.hasExitTime = true;
                retRunCombat.exitTime = 1f;
                retRunCombat.duration = 0f;
                retRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                retRunCombat.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");
                retRunCombat.AddCondition(AnimatorConditionMode.If, 0f, "IsCombat");

                var retFall = act.AddTransition(stFall);
                retFall.hasExitTime = true;
                retFall.exitTime = 1f;
                retFall.duration = 0f;
                retFall.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            }

            EditorUtility.SetDirty(controller);
        }
    }
}
