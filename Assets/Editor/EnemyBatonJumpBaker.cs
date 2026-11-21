using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 4-frame Jump (Takeoff -> Rising 1 -> Rising 2 -> Apex Hang) baker for Enemy_Baton,
    /// matching Enemy_Knife_Jump.png choreography and timing structure.
    /// Strictly loads the 12 finalized vertical (0-deg) 64x64 part PNGs from disk,
    /// outputs Enemy_Baton_Jump.png (256x64) and preview_baton_jump_v1.png (1024x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonJumpBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 4;
        private const int SheetWidth = FrameSize * FrameCount;      // 256
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string JumpSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Jump.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_jump_v1.png";

        // Exact part-local pivots matching finalized EnemyBatonPartsGenerator v4 parts
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 37.0f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(26.5f, 34.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(36.5f, 35.0f);
        private static readonly Vector2 TorsoLocalLeftShoulderMid = new Vector2(35.5f, 35.0f);
        private static readonly Vector2 TorsoLocalLeftShoulderBack = new Vector2(27.5f, 34.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.0f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 35.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 35.0f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 BatonLocalGrip = new Vector2(31.5f, 39.5f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.25f, 37.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF); // #141215

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct JumpFramePose
        {
            public string Label;
            public int TargetMinY;
            public float TorsoPitchDeg;
            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;
            public float RightUpperDeg;
            public float RightLowerDeg;
            public float BatonDeg;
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
            "08_Baton.png",
            "09_Leg_Front_Thigh.png",
            "10_Leg_Front_Calf.png",
            "11_Leg_Back_Thigh.png",
            "12_Leg_Back_Calf.png"
        };

        [MenuItem("Crow/Sprites/Bake Enemy Baton Jump Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            JumpFramePose[] poses = BuildJumpPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleJumpFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"{poses[f].Label}:{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(JumpSheetRelPath));
            AssetDatabase.ImportAsset(JumpSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureJumpSheetImporter(JumpSheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyBatonJumpBaker] Baked 4-frame Jump -> {JumpSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static JumpFramePose[] BuildJumpPoses()
        {
            return new[]
            {
                // F1: Crouched Takeoff Push-off (Back toe grounded Y=0, front knee driven high +68/-44, left arm reaching upward)
                new JumpFramePose
                {
                    Label = "F1",
                    TargetMinY = 0,
                    TorsoPitchDeg = 14f,
                    FrontThighDeg = 68f,
                    FrontCalfDeg = -44f,
                    BackThighDeg = -34f,
                    BackCalfDeg = -28f,
                    RightUpperDeg = -32f,
                    RightLowerDeg = 28f,
                    BatonDeg = 46f,
                    LeftUpperDeg = 62f,
                    LeftLowerDeg = 132f
                },
                // F2: Rising Ascent 1 (Airborne Y=4, high tucked lead knee +76/-46, left arm reaching peak forward-up)
                new JumpFramePose
                {
                    Label = "F2",
                    TargetMinY = 4,
                    TorsoPitchDeg = 11f,
                    FrontThighDeg = 76f,
                    FrontCalfDeg = -46f,
                    BackThighDeg = -20f,
                    BackCalfDeg = -42f,
                    RightUpperDeg = -28f,
                    RightLowerDeg = 36f,
                    BatonDeg = 52f,
                    LeftUpperDeg = 72f,
                    LeftLowerDeg = 142f
                },
                // F3: Rising Ascent 2 (Airborne Y=7, full upward tuck, back shin folded cleanly behind)
                new JumpFramePose
                {
                    Label = "F3",
                    TargetMinY = 7,
                    TorsoPitchDeg = 9f,
                    FrontThighDeg = 72f,
                    FrontCalfDeg = -40f,
                    BackThighDeg = -24f,
                    BackCalfDeg = -52f,
                    RightUpperDeg = -24f,
                    RightLowerDeg = 42f,
                    BatonDeg = 56f,
                    LeftUpperDeg = 46f,
                    LeftLowerDeg = 114f
                },
                // F4: Apex Hang (Airborne Y=6, knees opening toward descent, arms settling into mid-air guard)
                new JumpFramePose
                {
                    Label = "F4",
                    TargetMinY = 6,
                    TorsoPitchDeg = 9f,
                    FrontThighDeg = 56f,
                    FrontCalfDeg = -28f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -44f,
                    RightUpperDeg = -18f,
                    RightLowerDeg = 58f,
                    BatonDeg = 66f,
                    LeftUpperDeg = 36f,
                    LeftLowerDeg = 102f
                }
            };
        }

        private static string AssembleJumpFrame(Texture2D[] parts, JumpFramePose pose, out Color32[] outFrame)
        {
            const int PadY = 8;
            float torsoCCWDeg = -pose.TorsoPitchDeg;
            float centerX = 30.5f;

            Vector2 hipAnchor = new Vector2(centerX, 26.0f + PadY);
            Vector2 frontHip = new Vector2(hipAnchor.x + 0.5f, hipAnchor.y);
            Vector2 backHip = new Vector2(hipAnchor.x - 0.5f, hipAnchor.y);

            // 1) Render Front (09/10) and Back (11/12) legs with 1px continuous outline
            Color32[] frontLegBuf = RenderTwoSegmentLimb(parts[8], ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg, parts[9], CalfLocalKnee, pose.FrontCalfDeg, frontHip);
            Color32[] backLegBuf = RenderTwoSegmentLimb(parts[10], ThighLocalHip, ThighLocalKnee, pose.BackThighDeg, parts[11], CalfLocalKnee, pose.BackCalfDeg, backHip);

            int minSolePadded = Mathf.Min(GetMinOpaqueY(frontLegBuf), GetMinOpaqueY(backLegBuf));
            int shiftY = pose.TargetMinY - minSolePadded;

            ShiftBufferY(frontLegBuf, shiftY);
            ShiftBufferY(backLegBuf, shiftY);

            Vector2 waistWorld = new Vector2(centerX, hipAnchor.y + shiftY);
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.5f, waistWorld.y + 1.0f);
            Vector2 torsoPos = waistWorld;

            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderLocal = pose.LeftUpperDeg >= 15f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg <= -40f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            Color32[] buf = new Color32[FrameSize * FrameSize];

            // 2) Legs behind pelvis
            AlphaComposite(backLegBuf, buf);
            AlphaComposite(frontLegBuf, buf);

            // 3) Back Arm (Left arm 06/07 reaching forward & up ahead of torso)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg);
            Color32[] leftArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], leftArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], leftArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(leftArmLayer, ColOutline);
            AlphaComposite(leftArmLayer, buf);

            // 4) Pelvis (03_Pelvis)
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.5f);

            // 5) Torso (02_Torso)
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 6) Head (strictly 0-deg unrotated resting flush on leaned collar)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos) + new Vector2(0.7f, -0.5f);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) 16px Baton held cleanly at rightHandWorld
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);
            BlitRotatedPart(parts[7], buf, BatonLocalGrip, rightHandWorld, pose.BatonDeg);

            // 8) Front Right Arm with uninterrupted 1px #141215 separation outline over vest & baton grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);

            int finalMinY = GetMinOpaqueY(buf);
            if (finalMinY < FrameSize && finalMinY != pose.TargetMinY)
            {
                ShiftBufferY(buf, pose.TargetMinY - finalMinY);
            }

            MeasureBounds(buf, out int minX, out int maxX, out int minY, out int maxY);
            outFrame = buf;
            return $"Y=[{minY}..{maxY}],H={maxY - minY + 1},X=[{minX}..{maxX}]";

            Color32[] RenderTwoSegmentLimb(
                Texture2D thigh, Vector2 thighHipPivot, Vector2 thighKneePivot, float thighDeg,
                Texture2D calf, Vector2 calfKneePivot, float calfDeg,
                Vector2 rootHip)
            {
                Color32[] limb = new Color32[FrameSize * FrameSize];
                Vector2 kneeWorld = ComputeJointChild(rootHip, thighHipPivot, thighKneePivot, thighDeg);
                BlitRotatedPart(thigh, limb, thighHipPivot, rootHip, thighDeg, PartFilter.StripOutline);
                BlitRotatedPart(calf, limb, calfKneePivot, kneeWorld, calfDeg, PartFilter.StripOutline);
                FillInteriorOnePixelHoles(limb);
                AddLayerOutline(limb, ColOutline);
                return limb;
            }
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

        private static int GetMinOpaqueY(Color32[] buf)
        {
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (buf[y * FrameSize + x].a >= 128)
                        return y;
            return FrameSize;
        }

        private static void ShiftBufferY(Color32[] buf, int deltaY)
        {
            if (deltaY == 0) return;
            Color32[] shifted = new Color32[FrameSize * FrameSize];
            for (int y = 0; y < FrameSize; y++)
            {
                int ny = y + deltaY;
                if (ny < 0 || ny >= FrameSize) continue;
                Array.Copy(buf, y * FrameSize, shifted, ny * FrameSize, FrameSize);
            }
            Array.Copy(shifted, buf, buf.Length);
        }

        private static void MeasureBounds(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = FrameSize;
            maxX = -1;
            minY = FrameSize;
            maxY = -1;

            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (buf[y * FrameSize + x].a >= 128)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
        }

        // =====================================================================
        // Sheet Export, Importer Slicing & 4x Preview Sheet
        // =====================================================================
        private static void ConfigureJumpSheetImporter(string assetPath)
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
                    name = $"Enemy_Baton_Jump_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frames, JumpFramePose[] poses)
        {
            int pw = SheetWidth * PreviewScale;   // 1024
            int ph = SheetHeight * PreviewScale;  // 256
            Color32[] preview = new Color32[pw * ph];

            Color32 bgA = new Color32(34, 37, 44, 255);
            Color32 bgB = new Color32(42, 46, 54, 255);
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

            for (int f = 0; f < FrameCount; f++)
            {
                int cellX = f * FrameSize * PreviewScale;
                Color32[] frame = frames[f];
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
            }

            // Ground Y=0 baseline across bottom
            for (int y = 0; y < 3; y++)
                for (int x = 0; x < pw; x++)
                    preview[y * pw + x] = groundCol;

            // Standing Crown Y=54 horizontal dashed reference line
            int crownPy = StandingCrownY * PreviewScale;
            if (crownPy < ph - 1)
            {
                for (int x = 0; x < pw; x++)
                {
                    if ((x / 8) % 2 == 0)
                    {
                        preview[crownPy * pw + x] = crownCol;
                        preview[(crownPy + 1) * pw + x] = crownCol;
                    }
                }
            }

            // Vertical cell dividers & F1~F4 labels
            for (int f = 0; f < FrameCount; f++)
            {
                int cellX = f * FrameSize * PreviewScale;
                if (f > 0)
                {
                    for (int y = 0; y < ph; y++)
                        preview[y * pw + cellX] = dividerCol;
                }
                DrawLabel(preview, pw, ph, cellX + 10, ph - 26, poses[f].Label, labelCol, 3);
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
                    {
                        File.Replace(tmpPath, absPath, null, true);
                    }
                    else
                    {
                        File.Move(tmpPath, absPath);
                    }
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
                default: return new byte[7];
            }
        }
    }
}
