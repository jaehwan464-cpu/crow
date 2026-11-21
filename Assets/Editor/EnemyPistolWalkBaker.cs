using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Patrol Walk baker for Enemy_Pistol (Slum Pistol Enemy).
    /// References Enemy_Knife_Walk 6-frame patrol walk rhythm and Knife-proportioned 12 vertical parts
    /// from Assets/Sprites/Enemies/Pistol/Parts/, outputs Enemy_Pistol_Walk.png (384x64, PPU=64, Point),
    /// and builds a 4x Nearest-Neighbor preview at preview_pistol_walk_v1.png.
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyPistolWalkBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const int SheetHeight = FrameSize;             // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Pistol/Parts";
        private const string WalkSheetRelPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Walk.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Pistol/preview_pistol_walk_v1.png";

        // Exact part-local pivots locked to EnemyPistolPartsGenerator v2 (Enemy_Knife proportions)
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.8f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(34.5f, 37.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 PistolLocalGrip = new Vector2(28.5f, 38.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF); // #141215

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct WalkFramePose
        {
            public string Label;
            public float BodyDy;
            public float TorsoPitchDeg;
            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float FrontHipLiftDy;
            public float BackThighDeg;
            public float BackCalfDeg;
            public float BackHipLiftDy;
            public float RightUpperDeg;
            public float RightLowerDeg;
            public float PistolDeg;
            public float LeftUpperDeg;
            public float LeftLowerDeg;
        }

        private static readonly string[] PartFileNames =
        {
            "01_Head.png",
            "02_Torso.png",
            "03_Pelvis.png",
            "04_Arm_R_Upper.png",
            "05_Arm_R_Lower.png",
            "06_Arm_L_Upper.png",
            "07_Arm_L_Lower.png",
            "08_Pistol.png",
            "09_Leg_Front_Thigh.png",
            "10_Leg_Front_Calf.png",
            "11_Leg_Back_Thigh.png",
            "12_Leg_Back_Calf.png"
        };

        [MenuItem("Crow/Sprites/Bake Enemy Pistol Walk Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            WalkFramePose[] poses = BuildKnifeMatchedWalkPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleWalkFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"F{f + 1}({poses[f].Label}):{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(WalkSheetRelPath));
            AssetDatabase.ImportAsset(WalkSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureWalkSheetImporter(WalkSheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyPistolWalkBaker] Baked 6-frame Patrol Walk -> {WalkSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static WalkFramePose[] BuildKnifeMatchedWalkPoses()
        {
            // Natural relaxed walk pendulum (gentle shoulder swing + consistent ~12 deg elbow bend)
            // and slim tucked hips matching Enemy_Knife_Walk 6-frame gait.
            return new[]
            {
                // F1: Right Contact (R planted ahead, L trailing behind, R arm swings subtly back, L arm subtly forward)
                new WalkFramePose
                {
                    Label = "F1",
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 2.5f,
                    FrontThighDeg = 24f,
                    FrontCalfDeg = 5f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -12f,
                    BackHipLiftDy = 0.4f,
                    RightUpperDeg = -7f,
                    RightLowerDeg = 5f,
                    PistolDeg = 22f,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 10f
                },
                // F2: Right Passing (R support upright under pelvis, L knee bends forward & glides clear off floor)
                new WalkFramePose
                {
                    Label = "F2",
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 2.0f,
                    FrontThighDeg = -3f,
                    FrontCalfDeg = -2f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = 18f,
                    BackCalfDeg = -38f,
                    BackHipLiftDy = 1.0f,
                    RightUpperDeg = -1f,
                    RightLowerDeg = 11f,
                    PistolDeg = 27f,
                    LeftUpperDeg = 1f,
                    LeftLowerDeg = 7f
                },
                // F3: Left Reach / Right Push-off (L extends ahead to land, R pushes off behind, R arm swings forward)
                new WalkFramePose
                {
                    Label = "F3",
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 2.5f,
                    FrontThighDeg = -18f,
                    FrontCalfDeg = -9f,
                    FrontHipLiftDy = 0.3f,
                    BackThighDeg = 22f,
                    BackCalfDeg = 3f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = 4f,
                    RightLowerDeg = 16f,
                    PistolDeg = 32f,
                    LeftUpperDeg = -4f,
                    LeftLowerDeg = 2f
                },
                // F4: Left Contact (L planted ahead, R trailing behind, R arm at natural forward peak)
                new WalkFramePose
                {
                    Label = "F4",
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 2.5f,
                    FrontThighDeg = -22f,
                    FrontCalfDeg = -12f,
                    FrontHipLiftDy = 0.4f,
                    BackThighDeg = 24f,
                    BackCalfDeg = 5f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = 7f,
                    RightLowerDeg = 19f,
                    PistolDeg = 35f,
                    LeftUpperDeg = -6f,
                    LeftLowerDeg = 0f
                },
                // F5: Left Passing (L support upright under pelvis, R knee bends forward & glides clear off floor)
                new WalkFramePose
                {
                    Label = "F5",
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 2.0f,
                    FrontThighDeg = 18f,
                    FrontCalfDeg = -38f,
                    FrontHipLiftDy = 1.0f,
                    BackThighDeg = -3f,
                    BackCalfDeg = -2f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = 1f,
                    RightLowerDeg = 13f,
                    PistolDeg = 29f,
                    LeftUpperDeg = -1f,
                    LeftLowerDeg = 5f
                },
                // F6: Right Reach / Left Push-off (R extends ahead to land, L pushes off behind, R arm settles back)
                new WalkFramePose
                {
                    Label = "F6",
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 2.5f,
                    FrontThighDeg = 22f,
                    FrontCalfDeg = 3f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = -18f,
                    BackCalfDeg = -9f,
                    BackHipLiftDy = 0.3f,
                    RightUpperDeg = -4f,
                    RightLowerDeg = 8f,
                    PistolDeg = 24f,
                    LeftUpperDeg = 3f,
                    LeftLowerDeg = 9f
                }
            };
        }

        private static string AssembleWalkFrame(Texture2D[] parts, WalkFramePose pose, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];

            float torsoCCWDeg = -pose.TorsoPitchDeg;
            Vector2 waistWorld = new Vector2(31.2f, 27.0f + pose.BodyDy);
            // Align slim pelvis squarely under forward-pitched jacket hem so there is zero rear butt overhang
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.3f, waistWorld.y - 0.5f);
            Vector2 torsoPos = waistWorld;
            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // 1) Back leg (Left leg tucked cleanly inside pelvis silhouette)
            Vector2 backHipWorld = new Vector2(waistWorld.x - 0.1f, waistWorld.y - 2.0f + pose.BackHipLiftDy);
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            // 2) Back arm (Left arm hanging cleanly alongside front chest/hip without poking out rigidly)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // 3) Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.4f);

            // 4) Front leg (Right leg)
            Vector2 frontHipWorld = new Vector2(waistWorld.x + 0.6f, waistWorld.y - 2.0f + pose.FrontHipLiftDy);
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            // 5) Torso (Navy zip jacket + brown crossbody sling & pouch)
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 6) Head (strictly 0-deg unrotated)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) Pistol held cleanly at rightHandWorld
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);
            BlitRotatedPart(parts[7], buf, PistolLocalGrip, rightHandWorld, pose.PistolDeg);

            // 8) Front right arm with strict #141215 1px outline over jacket & gun grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);
            GroundFrameToY0(buf, out int minX, out int maxX, out int minY, out int maxY, out string feetGroundSpan);

            outFrame = buf;
            return $"X=[{minX}..{maxX}] Y=[{minY}..{maxY}],H={maxY - minY + 1},Feet={feetGroundSpan}";
        }

        // =====================================================================
        // Blit, Transform & Cleanup Utilities
        // =====================================================================
        private static Vector2 TransformLocalToWorld(Vector2 localPt, Vector2 localPivot, float degCCW, Vector2 worldPivot)
        {
            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            Vector2 d = localPt - localPivot;
            return new Vector2(
                worldPivot.x + (d.x * cos - d.y * sin),
                worldPivot.y + (d.x * sin + d.y * cos));
        }

        private static Vector2 ComputeJointChild(Vector2 parentWorld, Vector2 localParentPivot, Vector2 localChildPivot, float degCCW)
        {
            return TransformLocalToWorld(localChildPivot, localParentPivot, degCCW, parentWorld);
        }

        private static void BlitRotatedPart(
            Texture2D src,
            Color32[] dst,
            Vector2 localPivot,
            Vector2 worldPivot,
            float degCCW,
            PartFilter filter = PartFilter.None)
        {
            int srcW = src.width;
            int srcH = src.height;
            Color32[] srcPx = src.GetPixels32();

            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            for (int dy = 0; dy < FrameSize; dy++)
            {
                for (int dx = 0; dx < FrameSize; dx++)
                {
                    float wx = dx + 0.5f - worldPivot.x;
                    float wy = dy + 0.5f - worldPivot.y;
                    float lx = wx * cos + wy * sin + localPivot.x;
                    float ly = -wx * sin + wy * cos + localPivot.y;

                    int sx = Mathf.FloorToInt(lx);
                    int sy = Mathf.FloorToInt(ly);
                    if (sx < 0 || sx >= srcW || sy < 0 || sy >= srcH) continue;

                    Color32 c = srcPx[sy * srcW + sx];
                    if (c.a <= 128) continue;
                    // Strictly strip #141215 perimeter outline without erasing dark gloves or shaded sleeves
                    if (filter == PartFilter.StripOutline && c.r <= 21 && c.g <= 19 && c.b <= 22 && c.r >= c.g && c.b >= c.g) continue;

                    c.a = 255;
                    dst[dy * FrameSize + dx] = c;
                }
            }
        }

        private static void StampUnrotatedExact(Texture2D src, Color32[] dst, Vector2 localPivot, Vector2 worldPivot)
        {
            int srcW = src.width;
            int srcH = src.height;
            Color32[] srcPx = src.GetPixels32();

            int offsetX = Mathf.RoundToInt(worldPivot.x - localPivot.x);
            int offsetY = Mathf.RoundToInt(worldPivot.y - localPivot.y);

            for (int sy = 0; sy < srcH; sy++)
            {
                int dy = sy + offsetY;
                if (dy < 0 || dy >= FrameSize) continue;
                for (int sx = 0; sx < srcW; sx++)
                {
                    int dx = sx + offsetX;
                    if (dx < 0 || dx >= FrameSize) continue;
                    Color32 c = srcPx[sy * srcW + sx];
                    if (c.a <= 128) continue;
                    c.a = 255;
                    dst[dy * FrameSize + dx] = c;
                }
            }
        }

        private static void AddLayerOutline(Color32[] layer, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    int idx = y * FrameSize + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        if (snapshot[(y + dy4[k]) * FrameSize + (x + dx4[k])].a >= 128)
                        {
                            layer[idx] = outlineCol;
                            break;
                        }
                    }
                }
            }
        }

        private static void AlphaComposite(Color32[] top, Color32[] bottom)
        {
            for (int i = 0; i < bottom.Length; i++)
            {
                if (top[i].a >= 128)
                {
                    Color32 c = top[i];
                    c.a = 255;
                    bottom[i] = c;
                }
            }
        }

        private static void FillInteriorOnePixelHoles(Color32[] buf)
        {
            Color32[] snapshot = (Color32[])buf.Clone();
            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    int idx = y * FrameSize + x;
                    if (snapshot[idx].a >= 128) continue;
                    Color32 up = snapshot[(y + 1) * FrameSize + x];
                    Color32 dn = snapshot[(y - 1) * FrameSize + x];
                    Color32 lf = snapshot[y * FrameSize + (x - 1)];
                    Color32 rt = snapshot[y * FrameSize + (x + 1)];
                    if (up.a >= 128 && dn.a >= 128 && lf.a >= 128 && rt.a >= 128)
                    {
                        buf[idx] = lf;
                    }
                }
            }
        }

        private static void GroundFrameToY0(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY, out string feetGroundSpan)
        {
            int curMinY = FrameSize;
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (buf[y * FrameSize + x].a >= 128)
                    {
                        curMinY = y;
                        break;
                    }
                }
                if (curMinY < FrameSize) break;
            }

            if (curMinY < FrameSize && curMinY != 0)
            {
                Color32[] shifted = new Color32[FrameSize * FrameSize];
                for (int y = 0; y < FrameSize; y++)
                {
                    int ny = y - curMinY;
                    if (ny < 0 || ny >= FrameSize) continue;
                    Array.Copy(buf, y * FrameSize, shifted, ny * FrameSize, FrameSize);
                }
                Array.Copy(shifted, buf, buf.Length);
            }

            minX = FrameSize;
            maxX = -1;
            minY = FrameSize;
            maxY = -1;
            int gMinX = FrameSize;
            int gMaxX = -1;

            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (buf[y * FrameSize + x].a < 128) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    if (y == 0)
                    {
                        if (x < gMinX) gMinX = x;
                        if (x > gMaxX) gMaxX = x;
                    }
                }
            }

            feetGroundSpan = gMaxX >= gMinX ? $"[{gMinX}..{gMaxX}]" : "none";
        }

        // =====================================================================
        // Importers, Preview & I/O
        // =====================================================================
        private static void ConfigureWalkSheetImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 64f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;

            SpriteMetaData[] metas = new SpriteMetaData[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = $"Enemy_Pistol_Walk_{i}",
                    rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                    alignment = (int)SpriteAlignment.BottomCenter,
                    pivot = new Vector2(0.5f, 0f)
                };
            }

            #pragma warning disable CS0618
            importer.spritesheet = metas;
            #pragma warning restore CS0618
            importer.SaveAndReimport();
        }

        private static void BuildPreviewSheet(Color32[][] frameBuffers, WalkFramePose[] poses)
        {
            int pw = SheetWidth * PreviewScale;   // 1536
            int ph = SheetHeight * PreviewScale; // 256
            Color32[] preview = new Color32[pw * ph];

            Color32 bgA = new Color32(28, 32, 42, 255);
            Color32 bgB = new Color32(36, 41, 53, 255);
            Color32 dividerCol = new Color32(95, 102, 118, 255);
            Color32 groundCol = new Color32(46, 224, 112, 255);
            Color32 crownCol = new Color32(236, 126, 118, 255);
            Color32 labelCol = new Color32(248, 248, 250, 255);

            for (int y = 0; y < ph; y++)
            {
                int cy = y / 16;
                for (int x = 0; x < pw; x++)
                {
                    int cx = x / 16;
                    preview[y * pw + x] = ((cx + cy) & 1) == 0 ? bgA : bgB;
                }
            }

            int cellW = FrameSize * PreviewScale; // 256
            for (int f = 0; f < FrameCount; f++)
            {
                int cellX = f * cellW;
                Color32[] frame = frameBuffers[f];
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 srcCol = frame[sy * FrameSize + sx];
                        if (srcCol.a < 128) continue;
                        for (int py = 0; py < PreviewScale; py++)
                        {
                            int dy = sy * PreviewScale + py;
                            for (int px = 0; px < PreviewScale; px++)
                            {
                                int dx = cellX + sx * PreviewScale + px;
                                preview[dy * pw + dx] = srcCol;
                            }
                        }
                    }
                }

                if (f > 0)
                {
                    for (int y = 0; y < ph; y++) preview[y * pw + cellX] = dividerCol;
                }
                DrawLabel(preview, pw, ph, cellX + 10, ph - 22, poses[f].Label, labelCol, 2);
            }

            for (int y = 0; y < 3; y++)
                for (int x = 0; x < pw; x++)
                    preview[y * pw + x] = groundCol;

            int crownPy = StandingCrownY * PreviewScale;
            for (int x = 0; x < pw; x++)
            {
                if ((x / 8) % 2 == 0)
                {
                    preview[crownPy * pw + x] = crownCol;
                    preview[(crownPy + 1) * pw + x] = crownCol;
                }
            }

            SavePng(preview, pw, ph, ToAbsolutePath(PreviewRelPath));
        }

        private static void BlitFrame(Color32[] frame, Color32[] sheet, int dstOffsetX, int sheetW)
        {
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    sheet[y * sheetW + (dstOffsetX + x)] = frame[y * FrameSize + x];
                }
            }
        }

        private static Texture2D LoadPng(string absPath)
        {
            if (!File.Exists(absPath)) throw new FileNotFoundException($"Missing PNG: {absPath}");
            Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.LoadImage(File.ReadAllBytes(absPath), false);
            return tex;
        }

        private static void SavePng(Color32[] pixels, int w, int h, string absPath)
        {
            string dir = Path.GetDirectoryName(absPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.SetPixels32(pixels);
            tex.Apply(false, false);
            byte[] pngBytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string tmpPath = absPath + ".tmp";
            File.WriteAllBytes(tmpPath, pngBytes);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (File.Exists(absPath))
                        File.Replace(tmpPath, absPath, null, true);
                    else
                        File.Move(tmpPath, absPath);
                    return;
                }
                catch (IOException) when (attempt < 4)
                {
                    System.Threading.Thread.Sleep(50);
                }
            }
        }

        private static string ToAbsolutePath(string assetRelativePath)
        {
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(root, assetRelativePath));
        }

        private static void DrawLabel(Color32[] buf, int w, int h, int x, int y, string text, Color32 color, int scale)
        {
            int cx = x;
            foreach (char ch in text)
            {
                byte[] glyph = GetGlyph5x7(ch);
                for (int row = 0; row < 7; row++)
                {
                    byte bits = glyph[row];
                    for (int col = 0; col < 5; col++)
                    {
                        if ((bits & (1 << (4 - col))) == 0) continue;
                        for (int sy = 0; sy < scale; sy++)
                        {
                            int py = y + (6 - row) * scale + sy;
                            if (py < 0 || py >= h) continue;
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = cx + col * scale + sx;
                                if (px >= 0 && px < w) buf[py * w + px] = color;
                            }
                        }
                    }
                }
                cx += 6 * scale;
            }
        }

        private static byte[] GetGlyph5x7(char c)
        {
            switch (c)
            {
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                default: return new byte[7];
            }
        }
    }
}
