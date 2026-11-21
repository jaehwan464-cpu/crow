using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Patrol Walk baker for Enemy_Baton (Slum Baton Enemy).
    /// Strictly loads the 12 finalized vertical (0-deg) 64x64 part PNGs from disk,
    /// assembles a seamless 6-frame patrol walk cycle (384x64), and outputs a 4x Nearest-Neighbor preview.
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonWalkBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount;      // 384
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string WalkSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Walk.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_walk_v4.png";

        // Exact part-local pivots matching finalized EnemyBatonPartsGenerator v4 parts
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 37.0f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(26.5f, 34.5f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(36.5f, 35.0f);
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

        [MenuItem("Crow/Sprites/Bake Enemy Baton Walk Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            WalkFramePose[] poses = BuildPatrolWalkPoses();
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

            Debug.Log($"[EnemyBatonWalkBaker] Baked 6-frame Patrol Walk -> {WalkSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static WalkFramePose[] BuildPatrolWalkPoses()
        {
            return new[]
            {
                // F1 - Contact R (Symmetrical lead +26/+6 Y=0, trail -24/-14 toe Y=0, Torso +5, ArmR -16/+24 Baton +42, ArmL +18/+44)
                new WalkFramePose
                {
                    Label = "F1",
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = 26f,
                    FrontCalfDeg = 6f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = -24f,
                    BackCalfDeg = -14f,
                    BackHipLiftDy = 0.8f,
                    RightUpperDeg = -16f,
                    RightLowerDeg = 24f,
                    BatonDeg = 42f,
                    LeftUpperDeg = 18f,
                    LeftLowerDeg = 44f
                },
                // F2 - Passing L (Symmetrical support -4/-2 Y=0, pass +16/-34 lifted +3px, Torso +5, ArmR -4/+28 Baton +48, ArmL +4/+34)
                new WalkFramePose
                {
                    Label = "F2",
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = -4f,
                    FrontCalfDeg = -2f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = 16f,
                    BackCalfDeg = -34f,
                    BackHipLiftDy = 2.1f,
                    RightUpperDeg = -4f,
                    RightLowerDeg = 28f,
                    BatonDeg = 48f,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 34f
                },
                // F3 - Reach L (Symmetrical push-off -18/-8 Y=0, reach +22/+2 ahead, Torso +5, ArmR +8/+34 Baton +54, ArmL -5/+22)
                new WalkFramePose
                {
                    Label = "F3",
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = -18f,
                    FrontCalfDeg = -8f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = 22f,
                    BackCalfDeg = 2f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = 8f,
                    RightLowerDeg = 34f,
                    BatonDeg = 54f,
                    LeftUpperDeg = -5f,
                    LeftLowerDeg = 22f
                },
                // F4 - Contact L (Exact mirror of F1: Back +26/+6 Y=0, Front -24/-14 toe Y=0, ArmR +10/+36 Baton +56, ArmL -6/+22)
                new WalkFramePose
                {
                    Label = "F4",
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = -24f,
                    FrontCalfDeg = -14f,
                    FrontHipLiftDy = 0.8f,
                    BackThighDeg = 26f,
                    BackCalfDeg = 6f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = 10f,
                    RightLowerDeg = 36f,
                    BatonDeg = 56f,
                    LeftUpperDeg = -6f,
                    LeftLowerDeg = 22f
                },
                // F5 - Passing R (Exact mirror of F2: Back -4/-2 Y=0, Front +16/-34 lifted +3px, ArmR -2/+28 Baton +48, ArmL +4/+34)
                new WalkFramePose
                {
                    Label = "F5",
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = 16f,
                    FrontCalfDeg = -34f,
                    FrontHipLiftDy = 2.1f,
                    BackThighDeg = -4f,
                    BackCalfDeg = -2f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = -2f,
                    RightLowerDeg = 28f,
                    BatonDeg = 48f,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 34f
                },
                // F6 - Reach R (Exact mirror of F3: Back -18/-8 Y=0, Front +22/+2 ahead, ArmR -12/+25 Baton +44, ArmL +16/+42)
                new WalkFramePose
                {
                    Label = "F6",
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = 22f,
                    FrontCalfDeg = 2f,
                    FrontHipLiftDy = 0.0f,
                    BackThighDeg = -18f,
                    BackCalfDeg = -8f,
                    BackHipLiftDy = 0.0f,
                    RightUpperDeg = -12f,
                    RightLowerDeg = 25f,
                    BatonDeg = 44f,
                    LeftUpperDeg = 16f,
                    LeftLowerDeg = 42f
                }
            };
        }

        private static string AssembleWalkFrame(Texture2D[] parts, WalkFramePose pose, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];

            // Align pelvis X flush under +5 deg forward-pitched torso centerline so rear hip does not protrude,
            // and share symmetrical hip X so F1~F3 (R lead) and F4~F6 (L lead) match cleanly without limping.
            float torsoCCWDeg = -pose.TorsoPitchDeg;
            Vector2 waistWorld = new Vector2(31.2f, 28.0f + pose.BodyDy);
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.6f, waistWorld.y + 1.0f);
            Vector2 torsoPos = waistWorld;
            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // 1) Back leg (Left leg)
            Vector2 backHipWorld = new Vector2(waistWorld.x, waistWorld.y + pose.BackHipLiftDy);
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            // 2) Back arm (Left arm with clean 1px separation outline, visible forward/side on all F1~F6)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // 3) Pelvis (aligned X + subtle 2.5 deg forward tilt matching torso)
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.5f);

            // 4) Front leg (Right leg)
            Vector2 frontHipWorld = new Vector2(waistWorld.x, waistWorld.y + pose.FrontHipLiftDy);
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            // 5) Torso (3/4 open olive-charcoal stab-proof vest)
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 6) Head (strictly 0-deg unrotated)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos) + new Vector2(0.5f, 0f);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) 16px Baton held cleanly at rightHandWorld
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);
            BlitRotatedPart(parts[7], buf, BatonLocalGrip, rightHandWorld, pose.BatonDeg);

            // 8) Front right arm with uninterrupted 1px #141215 separation outline over vest & baton grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);
            GroundFrameToY0(buf, out int minX, out int maxX, out int minY, out int maxY, out string feetGroundSpan);

            outFrame = buf;
            return $"Y=[{minY}..{maxY}],H={maxY - minY + 1},Feet={feetGroundSpan}";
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
                    if (filter == PartFilter.StripOutline && c.r <= 28 && c.g <= 26 && c.b <= 30) continue;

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
            minX = FrameSize;
            maxX = -1;
            minY = FrameSize;
            maxY = -1;

            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (buf[y * FrameSize + x].a < 128) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            if (minY > 0 && minY < FrameSize)
            {
                Color32[] shifted = new Color32[FrameSize * FrameSize];
                for (int y = minY; y < FrameSize; y++)
                {
                    int ny = y - minY;
                    for (int x = 0; x < FrameSize; x++)
                    {
                        shifted[ny * FrameSize + x] = buf[y * FrameSize + x];
                    }
                }
                Array.Copy(shifted, buf, buf.Length);
                maxY -= minY;
                minY = 0;
            }

            int gxLo = FrameSize;
            int gxHi = -1;
            for (int x = 0; x < FrameSize; x++)
            {
                if (buf[x].a >= 128)
                {
                    if (x < gxLo) gxLo = x;
                    if (x > gxHi) gxHi = x;
                }
            }
            feetGroundSpan = gxHi >= gxLo ? $"[{gxLo}..{gxHi}]" : "none";
        }

        // =====================================================================
        // 4x Nearest-Neighbor Inspection Sheet (1536x256, 1 Row x 6 Frames)
        // =====================================================================
        private static void BuildPreviewSheet(Color32[][] frames, WalkFramePose[] poses)
        {
            int dstW = SheetWidth * PreviewScale;   // 1536
            int dstH = SheetHeight * PreviewScale;  // 256
            Color32[] previewPx = new Color32[dstW * dstH];

            // Background checkerboard per 64x64 cell
            for (int y = 0; y < dstH; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    int colIdx = x / (FrameSize * PreviewScale);
                    bool alt = (((x / 16) + (y / 16)) & 1) == 0;
                    Color32 bg = (colIdx & 1) == 0
                        ? (alt ? new Color32(0x28, 0x2A, 0x34, 0xFF) : new Color32(0x22, 0x24, 0x2D, 0xFF))
                        : (alt ? new Color32(0x2E, 0x30, 0x3C, 0xFF) : new Color32(0x27, 0x29, 0x33, 0xFF));
                    previewPx[y * dstW + x] = bg;
                }
            }

            // Y=0 green floor baseline
            for (int y = 0; y <= 1; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    previewPx[y * dstW + x] = new Color32(0x2E, 0xD5, 0x73, 0xFF);
                }
            }

            // Y=54px red dashed standing crown reference line
            int crownY = StandingCrownY * PreviewScale;
            for (int y = crownY; y < crownY + 2 && y < dstH; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    if ((x / 8) % 2 == 0)
                    {
                        previewPx[y * dstW + x] = new Color32(0xE8, 0x41, 0x48, 0xC8);
                    }
                }
            }

            for (int f = 0; f < FrameCount; f++)
            {
                int cellX = f * FrameSize * PreviewScale;
                if (f > 0)
                {
                    for (int y = 0; y < dstH; y++)
                    {
                        previewPx[y * dstW + cellX] = new Color32(0x55, 0x5B, 0x6E, 0xFF);
                    }
                }

                Draw4xFrame(frames[f], previewPx, dstW, cellX);
                DrawLabel(previewPx, dstW, dstH, cellX + 10, dstH - 28, poses[f].Label, new Color32(0xF5, 0xF6, 0xFA, 0xFF), 3);
            }

            SavePng(previewPx, dstW, dstH, ToAbsolutePath(PreviewRelPath));
        }

        private static void Draw4xFrame(Color32[] frame, Color32[] dst, int dstW, int dstX0)
        {
            for (int sy = 0; sy < FrameSize; sy++)
            {
                for (int sx = 0; sx < FrameSize; sx++)
                {
                    Color32 c = frame[sy * FrameSize + sx];
                    if (c.a < 128) continue;
                    for (int py = 0; py < PreviewScale; py++)
                    {
                        int dy = sy * PreviewScale + py;
                        for (int px = 0; px < PreviewScale; px++)
                        {
                            int dx = dstX0 + sx * PreviewScale + px;
                            dst[dy * dstW + dx] = c;
                        }
                    }
                }
            }
        }

        // =====================================================================
        // Importers, Disk I/O & Glyph Labels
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

            SpriteMetaData[] metas = new SpriteMetaData[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = $"Enemy_Baton_Walk_{i}",
                    rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                    alignment = (int)SpriteAlignment.BottomCenter,
                    pivot = new Vector2(0.5f, 0f)
                };
            }

#pragma warning disable CS0618
            importer.spritesheet = metas;
#pragma warning restore CS0618
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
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
            File.WriteAllBytes(absPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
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
                                if (px < 0 || px >= w) continue;
                                buf[py * w + px] = color;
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
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
                case '3': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x01, 0x11, 0x0E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                default:  return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
            }
        }
    }
}
