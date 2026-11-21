using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Death (Hit Impact -> Knee Buckle -> Backward Collapse -> Ground Slam -> Settle -> Dead Hold)
    /// baker for Enemy_Baton matching Enemy_Knife_Death.png cadence.
    /// Strictly loads the 12 finalized vertical (0-deg) 64x64 part PNGs from disk,
    /// renders on a 96x96 padded scratch canvas so supine poses never clip before framing into 64x64,
    /// outputs Enemy_Baton_Death.png (384x64) and preview_baton_death_v1.png (1536x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonDeathBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount;      // 384
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const int PadSize = 96;
        private const int PadOffset = 16;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string DeathSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Death.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_death_v1.png";

        // Exact part-local pivots matching finalized EnemyBatonPartsGenerator v4 parts
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 37.0f);
        private static readonly Vector2 TorsoLocalRightShoulderMid = new Vector2(28.5f, 34.5f);
        private static readonly Vector2 TorsoLocalRightShoulderFwd = new Vector2(32.5f, 34.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(36.5f, 35.0f);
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

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);    // #141215
        private static readonly Color32 ColSkinShadow = new Color32(0xB0, 0x7A, 0x54, 0xFF); // #B07A54
        private static readonly Color32 ColSparkRed = new Color32(0xA3, 0x16, 0x21, 0xFF);   // #A31621

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct DeathFramePose
        {
            public string Label;
            public float PelvisX;
            public float PelvisY;
            public float TorsoDeg;     // (-) = leaning/falling backward (-X)
            public float HeadDeg;      // 0 for F1~F2, tilted back (-) for F3~F6
            public Vector2 HeadNudge;
            public float HeadLift;

            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;

            public float RightArmUpDeg;
            public float RightArmLoDeg;
            public bool RightShoulderFwd;

            public float LeftArmUpDeg;
            public float LeftArmLoDeg;
            public bool HideLeftArm;

            public float BatonDeg;
            public bool BatonDetached;
            public Vector2 BatonWorldOffsetFromPelvis;

            public bool HasHitSparks;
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

        [MenuItem("Crow/Sprites/Bake Enemy Baton Death Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            DeathFramePose[] poses = BuildDeathPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleDeathFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"{poses[f].Label}:{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(DeathSheetRelPath));
            AssetDatabase.ImportAsset(DeathSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureDeathSheetImporter(DeathSheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyBatonDeathBaker] Baked 6-frame Death -> {DeathSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static DeathFramePose[] BuildDeathPoses()
        {
            return new[]
            {
                // F1: Hit Impact - Backward recoil -12 deg, head 0 deg, crimson hit sparks ahead of vest, baton held down
                new DeathFramePose
                {
                    Label = "F1",
                    PelvisX = 29.5f,
                    PelvisY = 23f,
                    TorsoDeg = -12f,
                    HeadDeg = 0f,
                    HeadNudge = new Vector2(-0.5f, -0.5f),
                    HeadLift = 0f,
                    FrontThighDeg = 26f,
                    FrontCalfDeg = 6f,
                    BackThighDeg = -28f,
                    BackCalfDeg = -28f,
                    RightArmUpDeg = -18f,
                    RightArmLoDeg = 42f,
                    RightShoulderFwd = false,
                    LeftArmUpDeg = -52f,
                    LeftArmLoDeg = 20f,
                    HideLeftArm = false,
                    BatonDeg = 68f,
                    BatonDetached = false,
                    HasHitSparks = true
                },
                // F2: Knee Buckle Forward - Pelvis drops, knees buckle deeply, torso leans back -16 deg, head 0 deg
                new DeathFramePose
                {
                    Label = "F2",
                    PelvisX = 28.5f,
                    PelvisY = 17f,
                    TorsoDeg = -16f,
                    HeadDeg = 0f,
                    HeadNudge = new Vector2(-0.4f, -0.5f),
                    HeadLift = 0f,
                    FrontThighDeg = 48f,
                    FrontCalfDeg = -45f,
                    BackThighDeg = 25f,
                    BackCalfDeg = -55f,
                    RightArmUpDeg = 12f,
                    RightArmLoDeg = 35f,
                    RightShoulderFwd = false,
                    LeftArmUpDeg = -36f,
                    LeftArmLoDeg = 10f,
                    HideLeftArm = false,
                    BatonDeg = 68f,
                    BatonDetached = false,
                    HasHitSparks = false
                },
                // F3: Backward Collapse - Torso -46 deg, Head tilts back -26 deg, baton detaches spinning mid-air ahead of knees
                new DeathFramePose
                {
                    Label = "F3",
                    PelvisX = 25.5f,
                    PelvisY = 10f,
                    TorsoDeg = -46f,
                    HeadDeg = -26f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -0.8f,
                    FrontThighDeg = 72f,
                    FrontCalfDeg = -75f,
                    BackThighDeg = 55f,
                    BackCalfDeg = -80f,
                    RightArmUpDeg = 32f,
                    RightArmLoDeg = 75f,
                    RightShoulderFwd = false,
                    LeftArmUpDeg = -55f,
                    LeftArmLoDeg = -15f,
                    HideLeftArm = false,
                    BatonDeg = 115f,
                    BatonDetached = true,
                    BatonWorldOffsetFromPelvis = new Vector2(15f, -3f),
                    HasHitSparks = false
                },
                // F4: Ground Slam - Back hits floor (-74 deg), Head -52 deg, front knee rebounds up, baton slams flat on ground
                new DeathFramePose
                {
                    Label = "F4",
                    PelvisX = 28.0f,
                    PelvisY = 5f,
                    TorsoDeg = -74f,
                    HeadDeg = -52f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.0f,
                    FrontThighDeg = 132f,
                    FrontCalfDeg = 18f,
                    BackThighDeg = 85f,
                    BackCalfDeg = 90f,
                    RightArmUpDeg = 68f,
                    RightArmLoDeg = 62f,
                    RightShoulderFwd = true,
                    LeftArmUpDeg = -118f,
                    LeftArmLoDeg = -105f,
                    HideLeftArm = false,
                    BatonDeg = 92f,
                    BatonDetached = true,
                    BatonWorldOffsetFromPelvis = new Vector2(20f, -3f),
                    HasHitSparks = false
                },
                // F5: Settle - Flat supine (-88 deg), Head -76 deg, legs flat on Y=0, baton resting flat ahead of boots
                new DeathFramePose
                {
                    Label = "F5",
                    PelvisX = 29.0f,
                    PelvisY = 4f,
                    TorsoDeg = -88f,
                    HeadDeg = -76f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.2f,
                    FrontThighDeg = 81f,
                    FrontCalfDeg = 91f,
                    BackThighDeg = 83f,
                    BackCalfDeg = 91f,
                    RightArmUpDeg = 84f,
                    RightArmLoDeg = 78f,
                    RightShoulderFwd = true,
                    LeftArmUpDeg = -155f,
                    LeftArmLoDeg = -155f,
                    HideLeftArm = true,
                    BatonDeg = 90f,
                    BatonDetached = true,
                    BatonWorldOffsetFromPelvis = new Vector2(21f, -2f),
                    HasHitSparks = false
                },
                // F6: Dead Hold - Horizontal supine (-90 deg), Head -78 deg, slight boot splay, baton lying on floor ahead of boots
                new DeathFramePose
                {
                    Label = "F6",
                    PelvisX = 29.0f,
                    PelvisY = 4f,
                    TorsoDeg = -90f,
                    HeadDeg = -78f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.2f,
                    FrontThighDeg = 82f,
                    FrontCalfDeg = 91f,
                    BackThighDeg = 84f,
                    BackCalfDeg = 93f,
                    RightArmUpDeg = 86f,
                    RightArmLoDeg = 80f,
                    RightShoulderFwd = true,
                    LeftArmUpDeg = -155f,
                    LeftArmLoDeg = -155f,
                    HideLeftArm = true,
                    BatonDeg = 90f,
                    BatonDetached = true,
                    BatonWorldOffsetFromPelvis = new Vector2(21f, -2f),
                    HasHitSparks = false
                }
            };
        }

        private static string AssembleDeathFrame(Texture2D[] parts, DeathFramePose pose, out Color32[] outFrame)
        {
            Color32[] charBuf = new Color32[PadSize * PadSize];
            Color32[] batonBuf = new Color32[PadSize * PadSize];
            Color32[] sparkBuf = new Color32[PadSize * PadSize];

            Vector2 pelvisWorld = new Vector2(pose.PelvisX + PadOffset, pose.PelvisY + PadOffset);
            float torsoCCWDeg = -pose.TorsoDeg;
            Vector2 waistWorld = pelvisWorld + new Vector2(0f, -0.5f);

            Vector2 rightShoulderLocal = pose.RightShoulderFwd ? TorsoLocalRightShoulderFwd : TorsoLocalRightShoulderMid;
            Vector2 leftShoulderLocal = pose.LeftArmUpDeg < -35f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderFwd;
            Vector2 rightShoulderWorld = TransformLocalToWorld(rightShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            // 1) Back leg (11/12)
            Vector2 backHipWorld = pelvisWorld + new Vector2(-0.8f, -1.0f);
            Color32[] backLegLayer = RenderTwoSegmentLimb(parts[10], ThighLocalHip, ThighLocalKnee, pose.BackThighDeg, parts[11], CalfLocalKnee, pose.BackCalfDeg, backHipWorld);
            AlphaComposite(backLegLayer, charBuf);

            // 2) Left Arm (06/07, hidden in supine F5~F6)
            if (!pose.HideLeftArm)
            {
                Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftArmUpDeg);
                Color32[] leftArmLayer = new Color32[PadSize * PadSize];
                BlitRotatedPart(parts[5], leftArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftArmUpDeg, PartFilter.StripOutline);
                BlitRotatedPart(parts[6], leftArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftArmLoDeg, PartFilter.StripOutline);
                AddLayerOutline(leftArmLayer, ColOutline);
                AlphaComposite(leftArmLayer, charBuf);
            }

            // 3) Pelvis (03_Pelvis) & Front leg (09/10)
            float pelvisCCWDeg = torsoCCWDeg * 0.65f;
            BlitRotatedPart(parts[2], charBuf, PelvisLocalBelt, pelvisWorld, pelvisCCWDeg);

            Vector2 frontHipWorld = pelvisWorld + new Vector2(0.8f, -0.8f);
            Color32[] frontLegLayer = RenderTwoSegmentLimb(parts[8], ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg, parts[9], CalfLocalKnee, pose.FrontCalfDeg, frontHipWorld);
            AlphaComposite(frontLegLayer, charBuf);

            // 4) Torso (02_Torso)
            Color32[] torsoLayer = new Color32[PadSize * PadSize];
            BlitRotatedPart(parts[1], torsoLayer, TorsoLocalWaist, waistWorld, torsoCCWDeg);
            FillInteriorOnePixelHoles(torsoLayer, PadSize);
            AlphaComposite(torsoLayer, charBuf);

            // 5) Head: F1~F2 strictly 0 deg unrotated; F3~F6 tilted backward cleanly with closed 1px outline
            Vector2 neckAnchorWorld = TransformLocalToWorld(TorsoLocalNeck + new Vector2(0f, pose.HeadLift), TorsoLocalWaist, torsoCCWDeg, waistWorld) + pose.HeadNudge;
            if (Mathf.Abs(pose.HeadDeg) < 0.1f)
            {
                StampUnrotatedExact(parts[0], charBuf, HeadLocalBottomCenter, neckAnchorWorld);
            }
            else
            {
                float headCCWDeg = -pose.HeadDeg;
                Color32[] headLayer = new Color32[PadSize * PadSize];
                Texture2D closedEyeHead = BuildClosedEyeHeadTexture(parts[0]);
                BlitRotatedPart(closedEyeHead, headLayer, HeadLocalBottomCenter, neckAnchorWorld, headCCWDeg, PartFilter.None);
                UnityEngine.Object.DestroyImmediate(closedEyeHead);

                FillInteriorOnePixelHoles(headLayer, PadSize);
                SealNonOutlinePerimeter(headLayer, ColOutline);
                AlphaComposite(headLayer, charBuf);
            }

            // 6) Baton: held in hand (F1~F2) or detached & falling/lying on floor (F3~F6)
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightArmUpDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightArmLoDeg);

            if (!pose.BatonDetached)
            {
                BlitRotatedPart(parts[7], batonBuf, BatonLocalGrip, rightHandWorld, pose.BatonDeg, PartFilter.StripOutline);
                FillInteriorOnePixelHoles(batonBuf, PadSize);
                AddLayerOutline8(batonBuf, ColOutline);
                AlphaComposite(batonBuf, charBuf);
            }
            else
            {
                Vector2 batonWorldPos = pelvisWorld + pose.BatonWorldOffsetFromPelvis;
                BlitRotatedPart(parts[7], batonBuf, BatonLocalGrip, batonWorldPos, pose.BatonDeg, PartFilter.StripOutline);
                FillInteriorOnePixelHoles(batonBuf, PadSize);
                AddLayerOutline8(batonBuf, ColOutline);
            }

            // 7) Front Right Arm with uninterrupted 1px #141215 separation outline
            Color32[] frontArmLayer = new Color32[PadSize * PadSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightArmUpDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightArmLoDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, charBuf);

            FillInteriorOnePixelHoles(charBuf, PadSize);

            // F1 crimson hit sparks ahead of torso
            if (pose.HasHitSparks)
            {
                Vector2 chestFront = TransformLocalToWorld(new Vector2(37.5f, 32.0f), TorsoLocalWaist, torsoCCWDeg, waistWorld);
                int sx = Mathf.RoundToInt(chestFront.x);
                int sy = Mathf.RoundToInt(chestFront.y);
                PlotOpaque(sparkBuf, sx + 2, sy + 2, ColSparkRed);
                PlotOpaque(sparkBuf, sx + 3, sy + 2, ColSparkRed);
                PlotOpaque(sparkBuf, sx + 4, sy - 2, ColSparkRed);
            }

            // Compute bounds and frame cleanly inside 64x64 with lowest pixel strictly grounded at Y = 0
            MeasurePadBounds(charBuf, out int cMinX, out int cMaxX, out int cMinY, out int cMaxY);
            MeasurePadBounds(batonBuf, out int bMinX, out int bMaxX, out int bMinY, out int bMaxY);

            int combinedMinX = pose.BatonDetached ? Mathf.Min(cMinX, bMinX) : cMinX;
            int combinedMaxX = pose.BatonDetached ? Mathf.Max(cMaxX, bMaxX) : cMaxX;

            int shiftX = -PadOffset;
            if (combinedMinX + shiftX < 1) shiftX = 1 - combinedMinX;
            if (combinedMaxX + shiftX > FrameSize - 2) shiftX = (FrameSize - 2) - combinedMaxX;

            int shiftY = -cMinY; // Grounds character lowest pixel to Y = 0
            int batonShiftY = pose.BatonDetached && pose.TorsoDeg <= -70f ? -bMinY : shiftY; // Flat dropped baton on F4~F6 rests on Y=0

            outFrame = new Color32[FrameSize * FrameSize];
            CopyShifted(charBuf, outFrame, shiftX, shiftY);
            if (pose.BatonDetached)
            {
                CopyShifted(batonBuf, outFrame, shiftX, batonShiftY);
            }
            if (pose.HasHitSparks)
            {
                CopyShifted(sparkBuf, outFrame, shiftX, shiftY);
            }

            MeasureBounds64(outFrame, out int minX, out int maxX, out int minY, out int maxY);
            return $"Y=[{minY}..{maxY}],H={maxY - minY + 1},X=[{minX}..{maxX}]";

            Color32[] RenderTwoSegmentLimb(
                Texture2D thigh, Vector2 thighHipPivot, Vector2 thighKneePivot, float thighDeg,
                Texture2D calf, Vector2 calfKneePivot, float calfDeg,
                Vector2 rootHip)
            {
                Color32[] limb = new Color32[PadSize * PadSize];
                Vector2 kneeWorld = ComputeJointChild(rootHip, thighHipPivot, thighKneePivot, thighDeg);
                BlitRotatedPart(thigh, limb, thighHipPivot, rootHip, thighDeg, PartFilter.StripOutline);
                BlitRotatedPart(calf, limb, calfKneePivot, kneeWorld, calfDeg, PartFilter.StripOutline);
                FillInteriorOnePixelHoles(limb, PadSize);
                AddLayerOutline(limb, ColOutline);
                return limb;
            }
        }

        // =====================================================================
        // Padded 96x96 Blit, Transform & Cleanup Utilities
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

            for (int dy = 0; dy < PadSize; dy++)
            {
                for (int dx = 0; dx < PadSize; dx++)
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
                    dst[dy * PadSize + dx] = c;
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
                if (dy < 0 || dy >= PadSize) continue;
                for (int sx = 0; sx < srcW; sx++)
                {
                    int dx = sx + offsetX;
                    if (dx < 0 || dx >= PadSize) continue;
                    Color32 c = srcPx[sy * srcW + sx];
                    if (c.a <= 128) continue;
                    c.a = 255;
                    dst[dy * PadSize + dx] = c;
                }
            }
        }

        private static Texture2D BuildClosedEyeHeadTexture(Texture2D headTex)
        {
            Texture2D copy = new Texture2D(headTex.width, headTex.height, TextureFormat.RGBA32, false);
            copy.filterMode = FilterMode.Point;
            Color32[] px = headTex.GetPixels32();
            int w = headTex.width;
            // Mask open eye sclera (31,32) and pupil (32,32) smoothly with visor shadow (#B07A54)
            px[32 * w + 31] = ColSkinShadow;
            px[32 * w + 32] = ColSkinShadow;
            copy.SetPixels32(px);
            copy.Apply(false, false);
            return copy;
        }

        private static void SealNonOutlinePerimeter(Color32[] layer, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < PadSize - 1; y++)
            {
                for (int x = 1; x < PadSize - 1; x++)
                {
                    int idx = y * PadSize + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nb = snapshot[(y + dy4[k]) * PadSize + (x + dx4[k])];
                        if (nb.a < 128) continue;
                        bool nbIsOutline = nb.r <= 21 && nb.g <= 19 && nb.b <= 22 && nb.r >= nb.g && nb.b >= nb.g;
                        if (!nbIsOutline)
                        {
                            layer[idx] = outlineCol;
                            break;
                        }
                    }
                }
            }
        }

        private static void AddLayerOutline(Color32[] layer, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < PadSize - 1; y++)
            {
                for (int x = 1; x < PadSize - 1; x++)
                {
                    int idx = y * PadSize + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        if (snapshot[(y + dy4[k]) * PadSize + (x + dx4[k])].a >= 128)
                        {
                            layer[idx] = outlineCol;
                            break;
                        }
                    }
                }
            }
        }

        private static void AddLayerOutline8(Color32[] layer, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx8 = { -1, 1, 0, 0, -1, 1, -1, 1 };
            int[] dy8 = { 0, 0, -1, 1, -1, -1, 1, 1 };

            for (int y = 1; y < PadSize - 1; y++)
            {
                for (int x = 1; x < PadSize - 1; x++)
                {
                    int idx = y * PadSize + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        if (snapshot[(y + dy8[k]) * PadSize + (x + dx8[k])].a >= 128)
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

        private static void FillInteriorOnePixelHoles(Color32[] buf, int size)
        {
            Color32[] snapshot = (Color32[])buf.Clone();
            for (int y = 1; y < size - 1; y++)
            {
                for (int x = 1; x < size - 1; x++)
                {
                    int idx = y * size + x;
                    if (snapshot[idx].a >= 128) continue;
                    Color32 up = snapshot[(y + 1) * size + x];
                    Color32 dn = snapshot[(y - 1) * size + x];
                    Color32 lf = snapshot[y * size + (x - 1)];
                    Color32 rt = snapshot[y * size + (x + 1)];
                    if (up.a >= 128 && dn.a >= 128 && lf.a >= 128 && rt.a >= 128)
                    {
                        buf[idx] = lf;
                    }
                }
            }
        }

        private static void PlotOpaque(Color32[] buf, int x, int y, Color32 col)
        {
            if (x >= 0 && x < PadSize && y >= 0 && y < PadSize)
            {
                buf[y * PadSize + x] = col;
            }
        }

        private static void CopyShifted(Color32[] srcPad, Color32[] dst64, int shiftX, int shiftY)
        {
            for (int sy = 0; sy < PadSize; sy++)
            {
                int dy = sy + shiftY;
                if (dy < 0 || dy >= FrameSize) continue;
                for (int sx = 0; sx < PadSize; sx++)
                {
                    int dx = sx + shiftX;
                    if (dx < 0 || dx >= FrameSize) continue;
                    Color32 c = srcPad[sy * PadSize + sx];
                    if (c.a >= 128)
                    {
                        c.a = 255;
                        dst64[dy * FrameSize + dx] = c;
                    }
                }
            }
        }

        private static void MeasurePadBounds(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = PadSize;
            maxX = -1;
            minY = PadSize;
            maxY = -1;

            for (int y = 0; y < PadSize; y++)
            {
                for (int x = 0; x < PadSize; x++)
                {
                    if (buf[y * PadSize + x].a >= 128)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
        }

        private static void MeasureBounds64(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY)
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
        private static void ConfigureDeathSheetImporter(string assetPath)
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
                    name = $"Enemy_Baton_Death_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frames, DeathFramePose[] poses)
        {
            int pw = SheetWidth * PreviewScale;   // 1536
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

            for (int y = 0; y < 3; y++)
                for (int x = 0; x < pw; x++)
                    preview[y * pw + x] = groundCol;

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
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                default: return new byte[7];
            }
        }
    }
}
