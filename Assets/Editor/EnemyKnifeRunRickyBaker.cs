using System;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeRunRickyBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const float SheetPPU = 64f;

        private const int PreviewScale = 4;
        private const int PreviewWidth = SheetWidth * PreviewScale; // 1536
        private const int PreviewHeight = FrameSize * PreviewScale; // 256
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Knife/Parts";
        private const string SheetRelPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Run.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Knife/preview_knife_run_final_v1.png";

        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);        // #121014
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255);    // #141215
        private static readonly Color32 ColInnerTee = new Color32(30, 32, 38, 255);       // #1E2026
        private static readonly Color32 ColJacketDark = new Color32(51, 5, 10, 255);      // #33050A
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);     // #5E0F17
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);      // #851A24
        private static readonly Color32 ColBeltBase = new Color32(17, 19, 24, 255);       // #111318
        private static readonly Color32 ColSilverBuckle = new Color32(184, 196, 208, 255);// #B8C4D0
        private static readonly Color32 ColBladeMune = new Color32(92, 104, 120, 255);    // #5C6878
        private static readonly Color32 ColBladeSilver = new Color32(200, 212, 224, 255); // #C8D4E0
        private static readonly Color32 ColBladeWhite = new Color32(255, 255, 255, 255);  // #FFFFFF

        private enum PartFilter
        {
            All,
            OutlinesOnly,
            InteriorOnly
        }

        private struct FramePose
        {
            public string Label;
            public int CrownY;
            public bool Grounded;
            public float TorsoPitchDeg;

            public bool FrontRoleIsBackLeg;
            public float FrontRoleThighDeg;
            public float FrontRoleCalfDeg;
            public float BackRoleThighDeg;
            public float BackRoleCalfDeg;

            public float RightUpperDeg;
            public float RightLowerDeg;
            public float KnifeDeg;
            public float LeftUpperDeg;
            public float LeftLowerDeg;
        }

        private static readonly string[] PartFileNames =
        {
            "01_Head.png",           // 0
            "02_Torso.png",          // 1
            "03_Pelvis.png",         // 2
            "04_Arm_R_Upper.png",    // 3
            "05_Arm_R_Lower.png",    // 4
            "06_Arm_L_Upper.png",    // 5
            "07_Arm_L_Lower.png",    // 6
            "08_Knife.png",          // 7
            "09_Leg_Front_Thigh.png",// 8
            "10_Leg_Front_Calf.png", // 9
            "11_Leg_Back_Thigh.png", // 10
            "12_Leg_Back_Calf.png"   // 11
        };

        // Local pivots inside the 12 aligned 32x32 PNGs
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(16.0f, 9.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(15.5f, 7.0f);
        private static readonly Vector2 TorsoLocalFrontShoulder = new Vector2(12.2f, 17.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(16.5f, 18.0f);
        private static readonly Vector2 TorsoLocalLeftShoulderMid = new Vector2(13.8f, 17.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderBack = new Vector2(9.5f, 16.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(15.5f, 17.0f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(15.5f, 18.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(15.5f, 12.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(15.5f, 19.0f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(15.5f, 11.5f);
        private static readonly Vector2 KnifeLocalGrip = new Vector2(15.5f, 22.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(15.25f, 20.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(15.0f, 10.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(15.0f, 21.5f);

        [MenuItem("Tools/CROW/Bake Enemy Knife Run (Ricky Style, 12 PNGs)")]
        public static void BakeFromMenu()
        {
            Debug.Log(Bake());
        }

        public static string Bake()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string absPartsDir = Path.Combine(projectRoot, PartsRelDir);

            // Load strictly the 12 aligned PNGs from disk via File.ReadAllBytes
            Texture2D[] parts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                string absPath = Path.Combine(absPartsDir, PartFileNames[i]);
                if (!File.Exists(absPath))
                    throw new FileNotFoundException($"Missing aligned part PNG: {absPath}");
                parts[i] = LoadPngBytes(absPath);
            }

            try
            {
                FramePose[] poses = BuildRickyCycle();
                Color32[][] framePixels = new Color32[FrameCount][];
                Color32[][] legMasks = new Color32[FrameCount][];

                for (int f = 0; f < FrameCount; f++)
                    framePixels[f] = RenderFrame(parts, poses[f], out legMasks[f]);

                int legDiff14 = MeasureOpaqueDiff(legMasks[0], legMasks[3]);
                int legDiff25 = MeasureOpaqueDiff(legMasks[1], legMasks[4]);
                int legDiff36 = MeasureOpaqueDiff(legMasks[2], legMasks[5]);

                var sheetTex = new Texture2D(SheetWidth, FrameSize, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point
                };
                Color32[] sheetPixels = new Color32[SheetWidth * FrameSize];
                for (int f = 0; f < FrameCount; f++)
                {
                    Color32[] fp = framePixels[f];
                    for (int y = 0; y < FrameSize; y++)
                        Array.Copy(fp, y * FrameSize, sheetPixels, y * SheetWidth + f * FrameSize, FrameSize);
                }
                sheetTex.SetPixels32(sheetPixels);
                sheetTex.Apply(false);

                string absSheetPath = Path.Combine(projectRoot, SheetRelPath);
                Directory.CreateDirectory(Path.GetDirectoryName(absSheetPath) ?? string.Empty);
                File.WriteAllBytes(absSheetPath, sheetTex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(sheetTex);

                string absPreviewPath = Path.Combine(projectRoot, PreviewRelPath);
                BuildPreviewSheet(framePixels, poses, absPreviewPath);

                AssetDatabase.Refresh();
                ConfigureAndSliceRunSheet(SheetRelPath);
                ConfigurePreviewImporter(PreviewRelPath);
                AssetDatabase.SaveAssets();

                bool sceneDirty = SceneManager.GetActiveScene().isDirty;
                return $"Baked Final v1 Enemy_Knife_Run.png (384x64) + preview_knife_run_final_v1.png (1536x256) | LegOnlyDiff F1vF4={legDiff14}, F2vF5={legDiff25}, F3vF6={legDiff36} | SceneDirty={sceneDirty}";
            }
            finally
            {
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != null) UnityEngine.Object.DestroyImmediate(parts[i]);
            }
        }

        private static FramePose[] BuildRickyCycle()
        {
            return new[]
            {
                // F1: Right Contact Absorb (Grounded Y=0, knee cushions landing under 20-deg sprint lean, rear heel whips up)
                new FramePose
                {
                    Label = "F1",
                    CrownY = 48,
                    Grounded = true,
                    TorsoPitchDeg = 20f,
                    FrontRoleIsBackLeg = false,
                    FrontRoleThighDeg = 42f,
                    FrontRoleCalfDeg = -2f,
                    BackRoleThighDeg = -34f,
                    BackRoleCalfDeg = -84f,
                    LeftUpperDeg = 60f,
                    LeftLowerDeg = 136f,
                    RightUpperDeg = -46f,
                    RightLowerDeg = 14f,
                    KnifeDeg = 32f
                },
                // F2: Right Down Coil / Passing Drive (Grounded Y=0, LOWEST compressed point, stance knee flexed + rear heel tucked tight)
                new FramePose
                {
                    Label = "F2",
                    CrownY = 46,
                    Grounded = true,
                    TorsoPitchDeg = 21f,
                    FrontRoleIsBackLeg = false,
                    FrontRoleThighDeg = 26f,
                    FrontRoleCalfDeg = -26f,
                    BackRoleThighDeg = 38f,
                    BackRoleCalfDeg = -92f,
                    LeftUpperDeg = 2f,
                    LeftLowerDeg = 76f,
                    RightUpperDeg = -8f,
                    RightLowerDeg = 50f,
                    KnifeDeg = 52f
                },
                // F3: Right Push-off Explosive FLIGHT PEAK (Airborne minY=5, HIGHEST bound, lead knee rockets high + back leg extends)
                new FramePose
                {
                    Label = "F3",
                    CrownY = 50,
                    Grounded = false,
                    TorsoPitchDeg = 19f,
                    FrontRoleIsBackLeg = false,
                    FrontRoleThighDeg = -50f,
                    FrontRoleCalfDeg = -66f,
                    BackRoleThighDeg = 68f,
                    BackRoleCalfDeg = -26f,
                    LeftUpperDeg = -64f,
                    LeftLowerDeg = 12f,
                    RightUpperDeg = 32f,
                    RightLowerDeg = 92f,
                    KnifeDeg = 76f
                },
                // F4: Left Contact Absorb (Grounded Y=0)
                new FramePose
                {
                    Label = "F4",
                    CrownY = 48,
                    Grounded = true,
                    TorsoPitchDeg = 20f,
                    FrontRoleIsBackLeg = true,
                    FrontRoleThighDeg = 42f,
                    FrontRoleCalfDeg = -2f,
                    BackRoleThighDeg = -34f,
                    BackRoleCalfDeg = -84f,
                    LeftUpperDeg = -60f,
                    LeftLowerDeg = 16f,
                    RightUpperDeg = 34f,
                    RightLowerDeg = 94f,
                    KnifeDeg = 78f
                },
                // F5: Left Down Coil / Passing Drive (Grounded Y=0, LOWEST compressed point)
                new FramePose
                {
                    Label = "F5",
                    CrownY = 46,
                    Grounded = true,
                    TorsoPitchDeg = 21f,
                    FrontRoleIsBackLeg = true,
                    FrontRoleThighDeg = 26f,
                    FrontRoleCalfDeg = -26f,
                    BackRoleThighDeg = 38f,
                    BackRoleCalfDeg = -92f,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 76f,
                    RightUpperDeg = -6f,
                    RightLowerDeg = 50f,
                    KnifeDeg = 52f
                },
                // F6: Left Explosive FLIGHT PEAK (Airborne minY=5, HIGHEST bound)
                new FramePose
                {
                    Label = "F6",
                    CrownY = 50,
                    Grounded = false,
                    TorsoPitchDeg = 19f,
                    FrontRoleIsBackLeg = true,
                    FrontRoleThighDeg = -50f,
                    FrontRoleCalfDeg = -66f,
                    BackRoleThighDeg = 68f,
                    BackRoleCalfDeg = -26f,
                    LeftUpperDeg = 60f,
                    LeftLowerDeg = 136f,
                    RightUpperDeg = -44f,
                    RightLowerDeg = 16f,
                    KnifeDeg = 34f
                }
            };
        }

        private static Color32[] RenderFrame(Texture2D[] parts, FramePose pose, out Color32[] legMaskOut)
        {
            const float pelvisCenterX = 29.5f;
            float torsoCCWDeg = -pose.TorsoPitchDeg;

            // Spring-mass crouch compression on F1/F2/F4/F5, high bound on F3/F6
            int hemY = pose.CrownY - 23;
            int beltY = hemY - 1;
            float waistY = hemY;
            float pelvisBeltY = beltY;
            float hipY = pelvisBeltY - 0.5f;
            float hipX = pelvisCenterX;

            Vector2 waistWorld = new Vector2(pelvisCenterX, waistY);
            Vector2 frontShoulderWorld = TransformLocalToWorld(TorsoLocalFrontShoulder, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            Vector2 leftShoulderLocal = pose.LeftUpperDeg > 20f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg < -40f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 backShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            // Head strictly 0 deg (100% original unrotated pixels), nested over ~20-deg forward-leaning collar
            Color32[] headBuf = new Color32[FrameSize * FrameSize];
            GetOpaqueBounds(parts[0], out _, out int headMinY, out _, out int headMaxY);
            int headOx = Mathf.RoundToInt(pelvisCenterX + 4.8f - HeadLocalBottomCenter.x);
            int headOy = pose.CrownY - headMaxY;
            StampUnrotatedPartExact(headBuf, parts[0], headOx, headOy);

            // Swap leg asset pairs cleanly between F1~F3 and F4~F6 while keeping exact same angles & coordinates
            Texture2D frontRoleThigh = pose.FrontRoleIsBackLeg ? parts[10] : parts[8];
            Texture2D frontRoleCalf = pose.FrontRoleIsBackLeg ? parts[11] : parts[9];
            Texture2D backRoleThigh = pose.FrontRoleIsBackLeg ? parts[8] : parts[10];
            Texture2D backRoleCalf = pose.FrontRoleIsBackLeg ? parts[9] : parts[11];

            // Render legs +4px padded so rotated sole never clips before whole-body ground alignment
            const int padY = 4;
            Vector2 hipPadded = new Vector2(hipX, hipY + padY);
            Color32[] frontRoleLegBuf = RenderTwoSegmentLimb(
                frontRoleThigh, ThighLocalHip, ThighLocalKnee, pose.FrontRoleThighDeg,
                frontRoleCalf, CalfLocalKnee, pose.FrontRoleCalfDeg, hipPadded);
            Color32[] backRoleLegBuf = RenderTwoSegmentLimb(
                backRoleThigh, ThighLocalHip, ThighLocalKnee, pose.BackRoleThighDeg,
                backRoleCalf, CalfLocalKnee, pose.BackRoleCalfDeg, hipPadded);

            ShiftBufferY(frontRoleLegBuf, -padY);
            ShiftBufferY(backRoleLegBuf, -padY);

            legMaskOut = new Color32[FrameSize * FrameSize];
            AlphaComposite(legMaskOut, backRoleLegBuf);
            AlphaComposite(legMaskOut, frontRoleLegBuf);

            // Left arm (Back 06/07, 80~90-deg '<' bent elbow pumping) & Right arm (Front 04/05, counter-swing)
            Color32[] leftArmBuf = RenderTwoSegmentLimb(
                parts[5], ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg,
                parts[6], ArmLoLocalElbow, pose.LeftLowerDeg, backShoulderWorld);
            FillInteriorOnePixelHoles(leftArmBuf);
            RepairExposedCharacterOutline(leftArmBuf, headStartRow: FrameSize);

            // In mid-crossing frames (F2, F5), trim any stray left-arm pixels outside the torso contour
            if (Mathf.Abs(pose.LeftUpperDeg) <= 20f)
                TrimLeftArmBehindTorsoBack(leftArmBuf, waistWorld.x - 1.5f, waistWorld.x + 5.0f);

            Vector2 rightElbowWorld = frontShoulderWorld + RotateVector(ArmUpLocalElbow - ArmUpLocalShoulder, pose.RightUpperDeg);
            Vector2 rightHandWorld = rightElbowWorld + RotateVector(ArmLoLocalHand - ArmLoLocalElbow, pose.RightLowerDeg);

            Color32[] rightArmBuf = RenderTwoSegmentLimb(
                parts[3], ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg,
                parts[4], ArmLoLocalElbow, pose.RightLowerDeg, frontShoulderWorld);
            FillInteriorOnePixelHoles(rightArmBuf);
            BakeFrontRightArmVolumeAndOutline(rightArmBuf, frontShoulderWorld, rightElbowWorld, rightHandWorld);

            Color32[] knifeBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedKnifeCrisp(knifeBuf, parts[7], KnifeLocalGrip, rightHandWorld, pose.KnifeDeg);

            Color32[] bodyCanvas = new Color32[FrameSize * FrameSize];

            // 1) Legs behind pelvis with requested F1~F6 layering
            bool drawFrontRoleOnTop = !pose.FrontRoleIsBackLeg || pose.Label == "F4";
            if (drawFrontRoleOnTop)
            {
                AlphaComposite(bodyCanvas, backRoleLegBuf);
                AlphaComposite(bodyCanvas, frontRoleLegBuf);
            }
            else
            {
                AlphaComposite(bodyCanvas, frontRoleLegBuf);
                AlphaComposite(bodyCanvas, backRoleLegBuf);
            }

            // 2) Pelvis + 14-deg leaned Torso + Yaw clothing detail baking + closed 1px hem & front-center 2px buckle
            Color32[] torsoBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(torsoBuf, parts[1], TorsoLocalWaist, waistWorld, torsoCCWDeg, PartFilter.All);
            BakeTorsoYawAndClothingDetails(torsoBuf, pose, hemY);

            Color32[] pelvisBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(pelvisBuf, parts[2], PelvisLocalBelt, new Vector2(pelvisCenterX, pelvisBeltY), 0f, PartFilter.All);
            BakePelvisBeltAndFrontBuckle(pelvisBuf, beltY, torsoBuf, hemY);

            AlphaComposite(bodyCanvas, pelvisBuf);
            FillInteriorOnePixelHoles(bodyCanvas);
            RepairExposedCharacterOutline(bodyCanvas, headStartRow: hemY);

            AlphaComposite(bodyCanvas, torsoBuf);

            // 3) Composite Back Left Arm behind bodyCanvas (preserving sharp '<' elbow notch behind back!)
            Color32[] fullCanvas = new Color32[FrameSize * FrameSize];
            AlphaComposite(fullCanvas, leftArmBuf);
            AlphaComposite(fullCanvas, bodyCanvas);

            // 4) Unrotated 0-deg Head tucked 1px overlapping right in front of stand-up collar + Front Right Arm
            AlphaComposite(fullCanvas, headBuf);
            RestoreCollarTipBehindHead(fullCanvas, torsoBuf, hemY);
            AlphaComposite(fullCanvas, rightArmBuf);
            EnsureFrontBeltBuckleVisible(fullCanvas, beltY, torsoBuf, hemY);

            // 5) Attach razor-straight 08_Knife at right fist, with fist fingers gripping over handle
            Color32[] finalFrame = (Color32[])fullCanvas.Clone();
            AlphaComposite(finalFrame, knifeBuf);
            BlitRightFistOverGrip(finalFrame, rightArmBuf, rightHandWorld);
            EnsureFrontBeltBuckleVisible(finalFrame, beltY, torsoBuf, hemY);

            // Final whole-frame ground clearance alignment: Grounded (F1, F2, F4, F5) -> minY = 0; Airborne Flight (F3, F6) -> minY = 5
            int finalMinY = GetMinOpaqueY(finalFrame);
            int targetMinY = pose.Grounded ? 0 : 5;
            if (finalMinY < FrameSize && finalMinY != targetMinY)
            {
                int alignDeltaY = targetMinY - finalMinY;
                ShiftBufferY(finalFrame, alignDeltaY);
                ShiftBufferY(legMaskOut, alignDeltaY);
            }

            return finalFrame;
        }

        private static Color32[] RenderTwoSegmentLimb(
            Texture2D upperTex, Vector2 upperPivotA, Vector2 upperPivotB, float upperDeg,
            Texture2D lowerTex, Vector2 lowerPivotA, float lowerDeg, Vector2 rootWorld)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];
            Vector2 midJointWorld = rootWorld + RotateVector(upperPivotB - upperPivotA, upperDeg);

            BlitRotatedPart(buf, lowerTex, lowerPivotA, midJointWorld, lowerDeg, PartFilter.OutlinesOnly);
            BlitRotatedPart(buf, upperTex, upperPivotA, rootWorld, upperDeg, PartFilter.OutlinesOnly);
            BlitRotatedPart(buf, lowerTex, lowerPivotA, midJointWorld, lowerDeg, PartFilter.InteriorOnly);
            BlitRotatedPart(buf, upperTex, upperPivotA, rootWorld, upperDeg, PartFilter.InteriorOnly);

            return buf;
        }

        private static void BlitRotatedPart(
            Color32[] dst, Texture2D src, Vector2 localPivot, Vector2 worldPivot, float degCCW, PartFilter filter)
        {
            int w = src.width;
            int h = src.height;
            Color32[] srcPx = src.GetPixels32();

            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            for (int dy = 0; dy < FrameSize; dy++)
            {
                float wy = (dy + 0.5f) - worldPivot.y;
                for (int dx = 0; dx < FrameSize; dx++)
                {
                    float wx = (dx + 0.5f) - worldPivot.x;

                    float lx = wx * cos + wy * sin + localPivot.x;
                    float ly = -wx * sin + wy * cos + localPivot.y;

                    int sx = Mathf.FloorToInt(lx);
                    int sy = Mathf.FloorToInt(ly);
                    if (sx < 0 || sx >= w || sy < 0 || sy >= h)
                        continue;

                    Color32 col = srcPx[sy * w + sx];
                    if (col.a <= 10)
                        continue;

                    bool isOutline = IsExactOutlineColor(col);
                    if (filter == PartFilter.OutlinesOnly && !isOutline) continue;
                    if (filter == PartFilter.InteriorOnly && isOutline) continue;

                    col.a = 255;
                    dst[dy * FrameSize + dx] = col;
                }
            }
        }

        private static void TrimLeftArmBehindTorsoBack(Color32[] leftArmBuf, float minAllowedWorldX, float maxAllowedWorldX)
        {
            int minX = Mathf.RoundToInt(minAllowedWorldX);
            int maxX = Mathf.RoundToInt(maxAllowedWorldX);
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (x <= minX || x >= maxX)
                        leftArmBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);
        }

        private static void BakeFrontRightArmVolumeAndOutline(
            Color32[] rightArmBuf, Vector2 shoulderWorld, Vector2 elbowWorld, Vector2 handWorld)
        {
            // 1) Bake 3-tier sleeve volume (#851A24 top highlight -> #5E0F17 mid base -> #33050A bottom shadow)
            // while preserving #FF2A2A wrist tape and #D4A184/#966850 fist pixels
            Vector2 upperDir = (elbowWorld - shoulderWorld).normalized;
            Vector2 upperTopNormal = new Vector2(upperDir.y, -upperDir.x); // points toward +X/+Y (top/front of sleeve)
            if (upperTopNormal.x + upperTopNormal.y < 0f) upperTopNormal = -upperTopNormal;

            Vector2 lowerDir = (handWorld - elbowWorld).normalized;
            Vector2 lowerTopNormal = new Vector2(-lowerDir.y, lowerDir.x);
            if (lowerTopNormal.y < 0f) lowerTopNormal = -lowerTopNormal;

            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    Color32 c = rightArmBuf[y * FrameSize + x];
                    if (c.a <= 10 || IsExactOutlineColor(c)) continue;

                    // Keep wrist tape (#FF2A2A) and skin fist pixels untouched
                    bool isJacketSleeve =
                        (c.r == ColJacketHi.r && c.g == ColJacketHi.g && c.b == ColJacketHi.b) ||
                        (c.r == ColJacketBase.r && c.g == ColJacketBase.g && c.b == ColJacketBase.b) ||
                        (c.r == ColJacketDark.r && c.g == ColJacketDark.g && c.b == ColJacketDark.b);
                    if (!isJacketSleeve) continue;

                    Vector2 pt = new Vector2(x + 0.5f, y + 0.5f);
                    float distUpper = Vector2.Distance(pt, Vector2.Lerp(shoulderWorld, elbowWorld, 0.5f));
                    float distLower = Vector2.Distance(pt, Vector2.Lerp(elbowWorld, handWorld, 0.45f));

                    float signedPerp = (distUpper <= distLower)
                        ? Vector2.Dot(pt - shoulderWorld, upperTopNormal)
                        : Vector2.Dot(pt - elbowWorld, lowerTopNormal);

                    if (signedPerp > 0.35f)
                        rightArmBuf[y * FrameSize + x] = ColJacketHi;
                    else if (signedPerp < -0.35f)
                        rightArmBuf[y * FrameSize + x] = ColJacketDark;
                    else
                        rightArmBuf[y * FrameSize + x] = ColJacketBase;
                }
            }

            // 2) Wrap an unbroken 8-connected 1px #141215 separation outline around all non-outline right-arm pixels
            Color32[] copy = (Color32[])rightArmBuf.Clone();
            int[] dx8 = { -1, 1, 0, 0, -1, 1, -1, 1 };
            int[] dy8 = { 0, 0, -1, 1, -1, -1, 1, 1 };
            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        Color32 nc = copy[(y + dy8[k]) * FrameSize + (x + dx8[k])];
                        if (nc.a > 10 && !IsExactOutlineColor(nc))
                        {
                            rightArmBuf[y * FrameSize + x] = ColSeamOutline;
                            break;
                        }
                    }
                }
            }
        }

        private static void BlitRotatedKnifeCrisp(
            Color32[] knifeBuf, Texture2D knifeTex, Vector2 localPivot, Vector2 worldPivot, float degCCW)
        {
            BlitRotatedPart(knifeBuf, knifeTex, localPivot, worldPivot, degCCW, PartFilter.All);

            // Repair any 1px nearest-neighbor notch on the lower cutting edge (#FFFFFF / #C8D4E0) of the rotated blade
            int minBladeX = Mathf.Max(1, Mathf.RoundToInt(worldPivot.x) + 1);
            int maxBladeX = -1;
            int[] colMinY = new int[FrameSize];
            int[] colMaxY = new int[FrameSize];
            for (int x = 0; x < FrameSize; x++)
            {
                colMinY[x] = FrameSize;
                colMaxY[x] = -1;
                for (int y = 0; y < FrameSize; y++)
                {
                    if (knifeBuf[y * FrameSize + x].a > 10)
                    {
                        if (y < colMinY[x]) colMinY[x] = y;
                        if (y > colMaxY[x]) colMaxY[x] = y;
                        if (x > maxBladeX) maxBladeX = x;
                    }
                }
            }

            // Across the main blade span, ensure the lower white cutting edge descends monotonically in 1px steps with zero notches
            for (int x = minBladeX + 1; x <= maxBladeX - 1; x++)
            {
                if (colMaxY[x] < 0) continue;
                int prevMinY = colMinY[x - 1] < FrameSize ? colMinY[x - 1] : colMinY[x];
                int nextMinY = (x + 1 < FrameSize && colMinY[x + 1] < FrameSize) ? colMinY[x + 1] : colMinY[x];

                // Bridge any 2px drop cliff on the lower cutting edge
                if (prevMinY - colMinY[x] >= 2 && x - 1 > minBladeX)
                {
                    int fillY = prevMinY - 1;
                    knifeBuf[fillY * FrameSize + (x - 1)] = ColBladeWhite;
                    colMinY[x - 1] = fillY;
                }

                // If this column thinned to 1px or notched upward relative to neighbors, restore the lower edge pixel
                if (x <= maxBladeX - 2 && colMaxY[x] == colMinY[x] && colMinY[x] >= nextMinY && colMinY[x] > 1)
                {
                    int fillY = colMinY[x] - 1;
                    Color32 lowerCol = (x >= maxBladeX - 3) ? ColBladeSilver : ColBladeWhite;
                    knifeBuf[fillY * FrameSize + x] = lowerCol;
                    colMinY[x] = fillY;
                }
            }
        }

        private static void StampUnrotatedPartExact(Color32[] dst, Texture2D src, int ox, int oy)
        {
            int w = src.width;
            int h = src.height;
            Color32[] px = src.GetPixels32();
            for (int sy = 0; sy < h; sy++)
            {
                int dy = sy + oy;
                if (dy < 0 || dy >= FrameSize) continue;
                for (int sx = 0; sx < w; sx++)
                {
                    int dx = sx + ox;
                    if (dx < 0 || dx >= FrameSize) continue;
                    Color32 col = px[sy * w + sx];
                    if (col.a > 10)
                    {
                        col.a = 255;
                        dst[dy * FrameSize + dx] = col;
                    }
                }
            }
        }

        private static void BakeTorsoYawAndClothingDetails(Color32[] torsoBuf, FramePose pose, int hemY)
        {
            FillInteriorOnePixelHoles(torsoBuf);

            // Clear any rotated pixels dipping below the closed blouson hem row (hemY)
            for (int y = 0; y < hemY; y++)
                for (int x = 0; x < FrameSize; x++)
                    torsoBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);

            int[] leftX = new int[FrameSize];
            int[] rightX = new int[FrameSize];
            for (int y = 0; y < FrameSize; y++)
            {
                leftX[y] = FrameSize;
                rightX[y] = -1;
                for (int x = 0; x < FrameSize; x++)
                {
                    if (torsoBuf[y * FrameSize + x].a > 10)
                    {
                        if (x < leftX[y]) leftX[y] = x;
                        if (x > rightX[y]) rightX[y] = x;
                    }
                }
            }

            int bodyTopY = Mathf.Min(FrameSize - 4, hemY + 13);

            // Smooth 14-deg sloped back and front torso contours to eliminate 1px rotation stairstep glitches
            for (int y = hemY + 1; y < bodyTopY; y++)
            {
                if (leftX[y] >= FrameSize || leftX[y - 1] >= FrameSize || leftX[y + 1] >= FrameSize) continue;
                if (leftX[y] < leftX[y - 1] && leftX[y] < leftX[y + 1])
                    leftX[y] = leftX[y - 1];
                if (leftX[y] > leftX[y - 1] && leftX[y] > leftX[y + 1])
                    leftX[y] = leftX[y - 1];

                if (rightX[y] > rightX[y - 1] && rightX[y] > rightX[y + 1])
                    rightX[y] = rightX[y - 1];
                if (rightX[y] < rightX[y - 1] && rightX[y] < rightX[y + 1])
                    rightX[y] = rightX[y - 1];
            }

            // Yaw state from shoulder rotation:
            // +1 = Open Chest (F1, F6: Left arm forward), 0 = Neutral (F2, F5), -1 = Closed Chest (F3, F4: Right arm forward)
            int yawState = pose.LeftUpperDeg > 20f ? 1 : (pose.LeftUpperDeg < -40f ? -1 : 0);

            for (int y = hemY; y <= bodyTopY; y++)
            {
                if (leftX[y] >= FrameSize || rightX[y] < leftX[y]) continue;

                // Clear outside smoothed [leftX..rightX]
                for (int x = 0; x < FrameSize; x++)
                    if (x < leftX[y] || x > rightX[y])
                        torsoBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);

                int lx = leftX[y];
                int rx = rightX[y];
                int dy = y - hemY;

                // Requirement 3: Closed 1px dark bottom hem (#141215) at y == hemY
                if (dy == 0)
                {
                    for (int x = lx; x <= rx; x++)
                        torsoBuf[y * FrameSize + x] = ColSeamOutline;
                    continue;
                }

                // Closed 1px dark back outline & front outline (#141215)
                torsoBuf[y * FrameSize + lx] = ColSeamOutline;
                torsoBuf[y * FrameSize + rx] = ColSeamOutline;

                if (yawState > 0)
                {
                    // [F1, F6 - Open Chest]: Charcoal inner tee 2~3px wide + crisp 1px dark seam (#141215) + lapel highlight
                    int teeW = (dy >= 5 && dy <= 11) ? 3 : 2;
                    int teeLeft = Mathf.Max(lx + 3, rx - teeW);
                    int seamX = teeLeft - 1;

                    for (int x = lx + 1; x < rx; x++)
                    {
                        Color32 c;
                        if (x >= teeLeft)
                            c = ColInnerTee;
                        else if (x == seamX)
                            c = ColSeamOutline;
                        else if (x == seamX - 1 || (dy >= 7 && x == seamX - 2))
                            c = dy >= 4 ? ColJacketHi : ColJacketBase;
                        else if (x == lx + 1 || dy == 1)
                            c = ColJacketDark;
                        else
                            c = ColJacketBase;

                        torsoBuf[y * FrameSize + x] = c;
                    }
                }
                else if (yawState == 0)
                {
                    // [F2, F5 - Neutral Profile]: Charcoal inner tee 1~2px wide + clean lapel seam
                    int teeW = (dy >= 5 && dy <= 11) ? 2 : 1;
                    int teeLeft = Mathf.Max(lx + 3, rx - teeW);
                    int seamX = teeLeft - 1;

                    for (int x = lx + 1; x < rx; x++)
                    {
                        Color32 c;
                        if (x >= teeLeft)
                            c = ColInnerTee;
                        else if (x == seamX)
                            c = ColSeamOutline;
                        else if (dy >= 8 && x >= lx + 2)
                            c = ColJacketHi;
                        else if (x == lx + 1 || dy <= 2)
                            c = ColJacketDark;
                        else
                            c = ColJacketBase;

                        torsoBuf[y * FrameSize + x] = c;
                    }
                }
                else
                {
                    // [F3, F4 - Closed Chest]: Charcoal inner tee narrowed to 1px inside front outline + 3-tier back/shoulder crimson shading
                    int teeX = rx - 1;
                    int seamX = rx - 2;

                    for (int x = lx + 1; x < rx; x++)
                    {
                        Color32 c;
                        if (x == teeX && dy <= 12)
                            c = ColInnerTee;
                        else if (x == seamX)
                            c = ColJacketDark;
                        else if (dy >= 9)
                            c = (x == lx + 1) ? ColJacketBase : ColJacketHi;   // Top tier: #851A24 highlight
                        else if (dy >= 4)
                            c = (x == lx + 1 && dy <= 5) ? ColJacketDark : ColJacketBase; // Mid tier: #5E0F17 base
                        else
                            c = ColJacketDark;                                 // Bottom tier: #33050A shadow

                        torsoBuf[y * FrameSize + x] = c;
                    }
                }
            }

            // Stand-up collar (세운 깃) at top-back of torso (y = bodyTopY + 1 .. bodyTopY + 2) with closed 1px #141215 outline
            int collarBaseLx = leftX[bodyTopY] < FrameSize ? leftX[bodyTopY] : 28;
            for (int cy = bodyTopY + 1; cy <= bodyTopY + 3 && cy < FrameSize; cy++)
                for (int x = 0; x < FrameSize; x++)
                    torsoBuf[cy * FrameSize + x] = new Color32(0, 0, 0, 0);

            int cY1 = bodyTopY + 1;
            int cY2 = bodyTopY + 2;
            if (cY2 < FrameSize)
            {
                torsoBuf[cY1 * FrameSize + collarBaseLx] = ColSeamOutline;
                torsoBuf[cY1 * FrameSize + (collarBaseLx + 1)] = ColJacketDark;
                torsoBuf[cY1 * FrameSize + (collarBaseLx + 2)] = ColJacketHi;
                torsoBuf[cY1 * FrameSize + (collarBaseLx + 3)] = ColSeamOutline;

                torsoBuf[cY2 * FrameSize + collarBaseLx] = ColSeamOutline;
                torsoBuf[cY2 * FrameSize + (collarBaseLx + 1)] = ColSeamOutline;
                torsoBuf[cY2 * FrameSize + (collarBaseLx + 2)] = ColSeamOutline;
            }
        }

        private static void RestoreCollarTipBehindHead(Color32[] dst, Color32[] torsoBuf, int hemY)
        {
            int bodyTopY = Mathf.Min(FrameSize - 4, hemY + 13);
            for (int y = bodyTopY; y <= bodyTopY + 2 && y < FrameSize; y++)
            {
                for (int x = 26; x <= 31; x++)
                {
                    Color32 tc = torsoBuf[y * FrameSize + x];
                    if (tc.a > 10)
                        dst[y * FrameSize + x] = tc;
                }
            }
        }

        private static void BakePelvisBeltAndFrontBuckle(Color32[] dst, int beltY, Color32[] torsoBuf, int hemY)
        {
            if (beltY < 0 || beltY >= FrameSize || hemY < 0 || hemY >= FrameSize) return;

            int lx = FrameSize, rx = -1;
            for (int x = 0; x < FrameSize; x++)
            {
                if (torsoBuf[hemY * FrameSize + x].a > 10)
                {
                    if (x < lx) lx = x;
                    if (x > rx) rx = x;
                }
            }
            if (lx >= FrameSize || rx < lx) return;

            // Trim any pelvis pixels sticking out behind or ahead of the blouson hem width around the waist
            for (int y = Mathf.Max(0, beltY - 4); y <= beltY; y++)
            {
                int minAllowedX = (y == beltY) ? lx : (lx - 1);
                for (int x = 0; x < FrameSize; x++)
                {
                    if (x < minAllowedX || x > rx)
                        dst[y * FrameSize + x] = new Color32(0, 0, 0, 0);
                }
                if (y < beltY && dst[y * FrameSize + minAllowedX].a > 10)
                    dst[y * FrameSize + minAllowedX] = ColSeamOutline;
            }

            // Bake clean belt row right below the closed 1px #141215 blouson hem, with 2px silver buckle (#B8C4D0) fixed at front-center
            dst[beltY * FrameSize + lx] = ColSeamOutline;
            dst[beltY * FrameSize + rx] = ColSeamOutline;
            int buckleX1 = rx - 3;
            int buckleX2 = rx - 2;
            for (int x = lx + 1; x < rx; x++)
            {
                dst[beltY * FrameSize + x] = (x == buckleX1 || x == buckleX2) ? ColSilverBuckle : ColBeltBase;
            }
        }

        private static void EnsureFrontBeltBuckleVisible(Color32[] dst, int beltY, Color32[] torsoBuf, int hemY)
        {
            int lx = FrameSize, rx = -1;
            for (int x = 0; x < FrameSize; x++)
            {
                if (torsoBuf[hemY * FrameSize + x].a > 10)
                {
                    if (x < lx) lx = x;
                    if (x > rx) rx = x;
                }
            }
            if (lx >= FrameSize || rx < lx) return;

            int buckleX1 = rx - 3;
            int buckleX2 = rx - 2;
            dst[beltY * FrameSize + buckleX1] = ColSilverBuckle;
            dst[beltY * FrameSize + buckleX2] = ColSilverBuckle;
            if (buckleX1 - 1 > lx)
                dst[beltY * FrameSize + (buckleX1 - 1)] = ColBeltBase;
        }

        private static void BlitRightFistOverGrip(Color32[] dst, Color32[] rightArmBuf, Vector2 handWorld)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(handWorld.x - 2f));
            int maxX = Mathf.Min(FrameSize - 1, Mathf.CeilToInt(handWorld.x + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(handWorld.y - 2f));
            int maxY = Mathf.Min(FrameSize - 1, Mathf.CeilToInt(handWorld.y + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Color32 c = rightArmBuf[y * FrameSize + x];
                    if (c.a > 10 && !IsExactOutlineColor(c))
                        dst[y * FrameSize + x] = c;
                }
            }
        }

        private static void FillInteriorOnePixelHoles(Color32[] buf)
        {
            Color32[] copy = (Color32[])buf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;

                    int opaqueCount = 0;
                    Color32 fillCol = ColSeamOutline;
                    bool foundInterior = false;

                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nc = copy[(y + dy4[k]) * FrameSize + (x + dx4[k])];
                        if (nc.a > 10)
                        {
                            opaqueCount++;
                            if (!IsExactOutlineColor(nc) && !foundInterior)
                            {
                                fillCol = nc;
                                foundInterior = true;
                            }
                            else if (!foundInterior)
                            {
                                fillCol = nc;
                            }
                        }
                    }

                    if (opaqueCount >= 3)
                    {
                        fillCol.a = 255;
                        buf[y * FrameSize + x] = fillCol;
                    }
                }
            }
        }

        private static void RepairExposedCharacterOutline(Color32[] buf, int headStartRow)
        {
            Color32[] copy = (Color32[])buf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < FrameSize - 1; y++)
            {
                if (y >= headStartRow) continue;

                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;

                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nc = copy[(y + dy4[k]) * FrameSize + (x + dx4[k])];
                        if (nc.a > 10 && !IsExactOutlineColor(nc))
                        {
                            buf[y * FrameSize + x] = ColSeamOutline;
                            break;
                        }
                    }
                }
            }
        }

        private static void AlphaComposite(Color32[] dst, Color32[] src)
        {
            for (int i = 0; i < dst.Length; i++)
            {
                if (src[i].a > 10)
                {
                    Color32 c = src[i];
                    c.a = 255;
                    dst[i] = c;
                }
            }
        }

        private static int MeasureOpaqueDiff(Color32[] a, Color32[] b)
        {
            int diff = 0;
            for (int i = 0; i < a.Length && i < b.Length; i++)
                if ((a[i].a > 10) != (b[i].a > 10))
                    diff++;
            return diff;
        }

        private static void SmoothTorsoChestSpikes(Color32[] torsoBuf)
        {
            // Remove isolated 1px horizontal right-facing spikes on the rotated lower chest contour
            for (int pass = 0; pass < 2; pass++)
            {
                Color32[] copy = (Color32[])torsoBuf.Clone();
                for (int y = 24; y <= 38; y++)
                {
                    for (int x = 33; x < FrameSize - 1; x++)
                    {
                        if (copy[y * FrameSize + x].a <= 10) continue;
                        bool rightEmpty = copy[y * FrameSize + (x + 1)].a <= 10;
                        bool upEmpty = copy[(y + 1) * FrameSize + x].a <= 10;
                        bool downEmpty = copy[(y - 1) * FrameSize + x].a <= 10;
                        if (rightEmpty && upEmpty && downEmpty)
                        {
                            torsoBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);
                            if (copy[y * FrameSize + (x - 1)].a > 10)
                                torsoBuf[y * FrameSize + (x - 1)] = ColSeamOutline;
                        }
                    }
                }
            }
        }

        private static int GetMinOpaqueY(Color32[] buf)
        {
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (buf[y * FrameSize + x].a > 10)
                        return y;
            return FrameSize;
        }

        private static int GetMaxOpaqueY(Color32[] buf)
        {
            for (int y = FrameSize - 1; y >= 0; y--)
                for (int x = 0; x < FrameSize; x++)
                    if (buf[y * FrameSize + x].a > 10)
                        return y;
            return -1;
        }

        private static void ShiftBufferY(Color32[] buf, int deltaY)
        {
            if (deltaY == 0) return;
            Color32[] tmp = new Color32[buf.Length];
            for (int y = 0; y < FrameSize; y++)
            {
                int ny = y + deltaY;
                if (ny >= 0 && ny < FrameSize)
                    Array.Copy(buf, y * FrameSize, tmp, ny * FrameSize, FrameSize);
            }
            Array.Copy(tmp, buf, buf.Length);
        }

        private static bool IsExactOutlineColor(Color32 c)
        {
            return (c.r == ColOutline.r && c.g == ColOutline.g && c.b == ColOutline.b) ||
                   (c.r == ColSeamOutline.r && c.g == ColSeamOutline.g && c.b == ColSeamOutline.b);
        }

        private static Vector2 RotateVector(Vector2 v, float degCCW)
        {
            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        private static Vector2 TransformLocalToWorld(Vector2 localPos, Vector2 localPivot, float degCCW, Vector2 worldPivot)
        {
            return worldPivot + RotateVector(localPos - localPivot, degCCW);
        }

        private static bool GetOpaqueBounds(Texture2D tex, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = tex.width; minY = tex.height; maxX = -1; maxY = -1;
            Color32[] px = tex.GetPixels32();
            for (int y = 0; y < tex.height; y++)
                for (int x = 0; x < tex.width; x++)
                    if (px[y * tex.width + x].a > 10)
                    {
                        if (x < minX) minX = x; if (y < minY) minY = y;
                        if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                    }
            return maxX >= minX && maxY >= minY;
        }

        private static Texture2D LoadPngBytes(string absPath)
        {
            byte[] bytes = File.ReadAllBytes(absPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.LoadImage(bytes, false);
            return tex;
        }

        // =====================================================================
        // 4x Nearest-Neighbor Verification Sheet (1536x256, 1 Row x 6 Frames)
        // =====================================================================
        private static void BuildPreviewSheet(Color32[][] framePixels, FramePose[] poses, string absPreviewPath)
        {
            var preview = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(24, 28, 38, 255);
            Color32 bgB = new Color32(31, 36, 48, 255);
            Color32 cellBorder = new Color32(75, 88, 114, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crownLine = new Color32(255, 105, 105, 200);
            Color32 labelCol = new Color32(255, 180, 130, 255);

            int cellW = FrameSize * PreviewScale; // 256
            int groundPy = 0;
            int crownPy = StandingCrownY * PreviewScale + (PreviewScale - 1);

            for (int y = 0; y < PreviewHeight; y++)
            {
                for (int x = 0; x < PreviewWidth; x++)
                {
                    Color32 col = (((x / 16) + (y / 16)) % 2 == 0) ? bgA : bgB;
                    if (x > 0 && x % cellW == 0) col = cellBorder;
                    if (y == groundPy || y == groundPy + 1) col = groundLine;
                    if (y == crownPy && (x / 8) % 2 == 0) col = crownLine;
                    preview.SetPixel(x, y, col);
                }
            }

            for (int f = 0; f < FrameCount; f++)
            {
                int cellLeft = f * cellW;
                DrawPixelText(preview, cellLeft + 10, PreviewHeight - 10, poses[f].Label, 2, labelCol);

                Color32[] fp = framePixels[f];
                for (int y = 0; y < FrameSize; y++)
                {
                    for (int x = 0; x < FrameSize; x++)
                    {
                        Color32 c = fp[y * FrameSize + x];
                        if (c.a <= 10) continue;
                        c.a = 255;
                        for (int sy = 0; sy < PreviewScale; sy++)
                            for (int sx = 0; sx < PreviewScale; sx++)
                                preview.SetPixel(cellLeft + x * PreviewScale + sx, y * PreviewScale + sy, c);
                    }
                }
            }

            preview.Apply(false);
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, preview.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(preview);
        }

        private static void ConfigureAndSliceRunSheet(string relPath)
        {
            var importer = AssetImporter.GetAtPath(relPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = SheetPPU;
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
                var existing = dataProvider.GetSpriteRects();
                var rects = new SpriteRect[FrameCount];
                for (int i = 0; i < FrameCount; i++)
                {
                    GUID preservedId = (existing != null && i < existing.Length) ? existing[i].spriteID : GUID.Generate();
                    rects[i] = new SpriteRect
                    {
                        name = $"Enemy_Knife_Run_{i}",
                        spriteID = preservedId,
                        rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                        alignment = SpriteAlignment.BottomCenter,
                        pivot = new Vector2(0.5f, 0f)
                    };
                }
                dataProvider.SetSpriteRects(rects);
                dataProvider.Apply();
                importer.SaveAndReimport();
            }
        }

        private static void ConfigurePreviewImporter(string relPath)
        {
            var importer = AssetImporter.GetAtPath(relPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        private static void DrawPixelText(Texture2D tex, int startX, int topY, string text, int scale, Color32 col)
        {
            int cursorX = startX;
            foreach (char ch in text)
            {
                string[] glyph = GetGlyph3x5(ch);
                for (int row = 0; row < 5; row++)
                {
                    for (int colIdx = 0; colIdx < 3; colIdx++)
                    {
                        if (glyph[row][colIdx] != '1') continue;
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = cursorX + colIdx * scale + sx;
                                int py = topY - row * scale - sy;
                                if (px >= 0 && px < tex.width && py >= 0 && py < tex.height)
                                    tex.SetPixel(px, py, col);
                            }
                    }
                }
                cursorX += 4 * scale;
            }
        }

        private static string[] GetGlyph3x5(char ch) => char.ToUpperInvariant(ch) switch
        {
            'F' => new[] { "111", "100", "110", "100", "100" },
            '1' => new[] { "010", "110", "010", "010", "111" },
            '2' => new[] { "111", "001", "111", "100", "111" },
            '3' => new[] { "111", "001", "111", "001", "111" },
            '4' => new[] { "101", "101", "111", "001", "001" },
            '5' => new[] { "111", "100", "111", "001", "111" },
            '6' => new[] { "111", "100", "111", "101", "111" },
            _ => new[] { "000", "000", "000", "000", "000" }
        };
    }
}
