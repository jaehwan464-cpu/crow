using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Run baker for Enemy_Baton matching Enemy_Knife_Run crouch-sprint cadence.
    /// Strictly loads the 12 finalized vertical (0-deg) 64x64 part PNGs from disk,
    /// outputs Enemy_Baton_Run.png (384x64) and preview_baton_run_v1.png (1536x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonRunBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount;      // 384
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string RunSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Run.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_run_v1.png";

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

        private struct RunFramePose
        {
            public string Label;
            public bool Grounded;
            public float FlightLiftY;
            public float BodyDy;
            public float TorsoPitchDeg;
            public bool LeadIsBackLeg;
            public float LeadThighDeg;
            public float LeadCalfDeg;
            public float TrailThighDeg;
            public float TrailCalfDeg;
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

        [MenuItem("Crow/Sprites/Bake Enemy Baton Run Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            RunFramePose[] poses = BuildSprintCyclePoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleRunFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"{poses[f].Label}:{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(RunSheetRelPath));
            AssetDatabase.ImportAsset(RunSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureRunSheetImporter(RunSheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyBatonRunBaker] Baked 6-frame Sprint Run -> {RunSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static RunFramePose[] BuildSprintCyclePoses()
        {
            return new[]
            {
                // F1: Right Contact (Grounded, wide crouch-sprint lunging right leg ahead, left arm pumped high forward, baton swung back)
                new RunFramePose
                {
                    Label = "F1",
                    Grounded = true,
                    FlightLiftY = 0f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 14f,
                    LeadIsBackLeg = false,
                    LeadThighDeg = 36f,
                    LeadCalfDeg = 12f,
                    TrailThighDeg = -36f,
                    TrailCalfDeg = -55f,
                    LeftUpperDeg = 50f,
                    LeftLowerDeg = 128f,
                    RightUpperDeg = -32f,
                    RightLowerDeg = 22f,
                    BatonDeg = 42f
                },
                // F2: Right Passing (Grounded, wide athletic split: rear stance push -22/-28 + high forward knee drive +42/-42)
                new RunFramePose
                {
                    Label = "F2",
                    Grounded = true,
                    FlightLiftY = 0f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 14f,
                    LeadIsBackLeg = false,
                    LeadThighDeg = -22f,
                    LeadCalfDeg = -28f,
                    TrailThighDeg = 42f,
                    TrailCalfDeg = -42f,
                    LeftUpperDeg = -14f,
                    LeftLowerDeg = 52f,
                    RightUpperDeg = -6f,
                    RightLowerDeg = 44f,
                    BatonDeg = 50f
                },
                // F3: Right Push-off / Low Flight (Airborne +1px, front leg stretched far back, left knee driven forward high, left arm back)
                new RunFramePose
                {
                    Label = "F3",
                    Grounded = false,
                    FlightLiftY = 1.0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 14f,
                    LeadIsBackLeg = false,
                    LeadThighDeg = -42f,
                    LeadCalfDeg = -50f,
                    TrailThighDeg = 56f,
                    TrailCalfDeg = -18f,
                    LeftUpperDeg = -48f,
                    LeftLowerDeg = 18f,
                    RightUpperDeg = 14f,
                    RightLowerDeg = 72f,
                    BatonDeg = 62f
                },
                // F4: Left Contact (Grounded, exact mirrored legs from F1, right arm & baton pumped forward peak, left arm behind)
                new RunFramePose
                {
                    Label = "F4",
                    Grounded = true,
                    FlightLiftY = 0f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 14f,
                    LeadIsBackLeg = true,
                    LeadThighDeg = 36f,
                    LeadCalfDeg = 12f,
                    TrailThighDeg = -36f,
                    TrailCalfDeg = -55f,
                    LeftUpperDeg = -48f,
                    LeftLowerDeg = 18f,
                    RightUpperDeg = 16f,
                    RightLowerDeg = 74f,
                    BatonDeg = 64f
                },
                // F5: Left Passing (Grounded, exact mirrored legs from F2, wide stance-knee split balancing torso)
                new RunFramePose
                {
                    Label = "F5",
                    Grounded = true,
                    FlightLiftY = 0f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 14f,
                    LeadIsBackLeg = true,
                    LeadThighDeg = -22f,
                    LeadCalfDeg = -28f,
                    TrailThighDeg = 42f,
                    TrailCalfDeg = -42f,
                    LeftUpperDeg = -14f,
                    LeftLowerDeg = 52f,
                    RightUpperDeg = -4f,
                    RightLowerDeg = 44f,
                    BatonDeg = 50f
                },
                // F6: Left Push-off / Low Flight (Airborne +1px, exact mirrored legs from F3, left arm pumped high forward, baton back)
                new RunFramePose
                {
                    Label = "F6",
                    Grounded = false,
                    FlightLiftY = 1.0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 14f,
                    LeadIsBackLeg = true,
                    LeadThighDeg = -42f,
                    LeadCalfDeg = -50f,
                    TrailThighDeg = 56f,
                    TrailCalfDeg = -18f,
                    LeftUpperDeg = 50f,
                    LeftLowerDeg = 128f,
                    RightUpperDeg = -30f,
                    RightLowerDeg = 24f,
                    BatonDeg = 44f
                }
            };
        }

        private static string AssembleRunFrame(Texture2D[] parts, RunFramePose pose, out Color32[] outFrame)
        {
            // Render with +6px vertical safety buffer so angled legs & low sprint flight never clip before grounding
            const int PadY = 6;
            float torsoCCWDeg = -pose.TorsoPitchDeg;

            // Symmetrical leg rendering first to find exact sole minY
            Texture2D leadThigh = pose.LeadIsBackLeg ? parts[10] : parts[8];
            Texture2D leadCalf = pose.LeadIsBackLeg ? parts[11] : parts[9];
            Texture2D trailThigh = pose.LeadIsBackLeg ? parts[8] : parts[10];
            Texture2D trailCalf = pose.LeadIsBackLeg ? parts[9] : parts[11];

            Vector2 baseWaist = new Vector2(30.5f, 26.0f + PadY + pose.BodyDy);
            Vector2 hipAnchor = new Vector2(baseWaist.x, baseWaist.y);

            Color32[] leadLegBuf = RenderTwoSegmentLimb(leadThigh, ThighLocalHip, ThighLocalKnee, pose.LeadThighDeg, leadCalf, CalfLocalKnee, pose.LeadCalfDeg);
            Color32[] trailLegBuf = RenderTwoSegmentLimb(trailThigh, ThighLocalHip, ThighLocalKnee, pose.TrailThighDeg, trailCalf, CalfLocalKnee, pose.TrailCalfDeg);

            int minSolePadded = Mathf.Min(GetMinOpaqueY(leadLegBuf), GetMinOpaqueY(trailLegBuf));
            int targetMinY = pose.Grounded ? 0 : Mathf.RoundToInt(pose.FlightLiftY);
            int shiftY = targetMinY - minSolePadded;

            ShiftBufferY(leadLegBuf, shiftY);
            ShiftBufferY(trailLegBuf, shiftY);

            // Shift upper-body anchors cleanly by identical shiftY so legs stay connected seamlessly
            float passingCrouchDy = (pose.Label == "F2" || pose.Label == "F5") ? -1.0f : 0f;
            Vector2 waistWorld = new Vector2(baseWaist.x, baseWaist.y + shiftY + passingCrouchDy);
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.6f, waistWorld.y + 1.0f);
            Vector2 torsoPos = waistWorld;

            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderLocal = pose.LeftUpperDeg > 20f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg < -40f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            Color32[] buf = new Color32[FrameSize * FrameSize];

            // 1) Legs behind pelvis (in F4 Contact, Lead=Left Leg renders behind or clear; in F5 Passing, swinging front leg renders in front)
            bool drawTrailFirst = !pose.LeadIsBackLeg || pose.Label == "F4";
            if (drawTrailFirst)
            {
                AlphaComposite(trailLegBuf, buf);
                AlphaComposite(leadLegBuf, buf);
            }
            else
            {
                AlphaComposite(leadLegBuf, buf);
                AlphaComposite(trailLegBuf, buf);
            }

            // 2) Left Arm (Back pumping arm — forward/mid draws cleanly over/beside vest front edge; rear -54 deg pokes behind back!)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg);
            Color32[] leftArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], leftArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], leftArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(leftArmLayer, ColOutline);
            AlphaComposite(leftArmLayer, buf);

            // 3) Pelvis (X-aligned + subtle forward tilt matching +14 deg lean)
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.5f);

            // 4) Torso (+14 deg crouch-sprint forward lean)
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 5) Head (strictly 0-deg unrotated resting flush ahead on leaned collar)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos) + new Vector2(0.8f, -0.5f);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 6) 16px Baton held cleanly at rightHandWorld
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);
            BlitRotatedPart(parts[7], buf, BatonLocalGrip, rightHandWorld, pose.BatonDeg);

            // 7) Front Right Arm with uninterrupted 1px #141215 separation outline over vest & baton grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);
            MeasureBounds(buf, out int minX, out int maxX, out int minY, out int maxY);

            outFrame = buf;
            return $"Y=[{minY}..{maxY}],H={maxY - minY + 1},X=[{minX}..{maxX}]";

            // Local helper rendering both thigh and calf with continuous 1px #141215 outline
            Color32[] RenderTwoSegmentLimb(
                Texture2D thigh, Vector2 thighHipPivot, Vector2 thighKneePivot, float thighDeg,
                Texture2D calf, Vector2 calfKneePivot, float calfDeg)
            {
                Color32[] limb = new Color32[FrameSize * FrameSize];
                Vector2 kneeWorld = ComputeJointChild(hipAnchor, thighHipPivot, thighKneePivot, thighDeg);
                BlitRotatedPart(thigh, limb, thighHipPivot, hipAnchor, thighDeg, PartFilter.StripOutline);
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
                    if (buf[y * FrameSize + x].a < 128) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        // =====================================================================
        // 4x Nearest-Neighbor Inspection Sheet (1536x256, 1 Row x 6 Frames)
        // =====================================================================
        private static void BuildPreviewSheet(Color32[][] frames, RunFramePose[] poses)
        {
            int dstW = SheetWidth * PreviewScale;   // 1536
            int dstH = SheetHeight * PreviewScale;  // 256
            Color32[] previewPx = new Color32[dstW * dstH];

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
        private static void ConfigureRunSheetImporter(string assetPath)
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
                    name = $"Enemy_Baton_Run_{i}",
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
