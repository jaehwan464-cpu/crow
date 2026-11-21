using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Overhead Baton Swing Attack baker for Enemy_Baton,
    /// matching the 6-frame Wind-up -> Telegraph Peak -> Active Strike + Swing Smear -> Follow-through -> Recovery cadence.
    /// Strictly loads the 12 finalized vertical (0-deg) 64x64 part PNGs from disk,
    /// outputs Enemy_Baton_Attack.png (384x64) and preview_baton_attack_v1.png (1536x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonAttackBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount;      // 384
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string AttackSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Attack.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_attack_v1.png";

        // Exact part-local pivots matching finalized EnemyBatonPartsGenerator v4 parts
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 37.0f);
        private static readonly Vector2 TorsoLocalRightShoulderBase = new Vector2(26.5f, 34.5f);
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

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);      // #141215
        private static readonly Color32 ColSmearBright = new Color32(0xCB, 0xD5, 0xE1, 0xFF);  // #CBD5E1
        private static readonly Color32 ColSmearMid = new Color32(0x8F, 0xA3, 0xB8, 0xFF);     // #8FA3B8
        private static readonly Color32 ColSmearTail = new Color32(0x56, 0x65, 0x75, 0xFF);    // #566575

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct AttackFramePose
        {
            public string Label;
            public float PelvisOffsetX;
            public float BodyDy;
            public float TorsoPitchDeg;          // (+) = forward lunge (+X), (-) = backward windup coil (-X)
            public float RightShoulderAdvanceX;

            public float FrontThighDeg;
            public float FrontCalfDeg;
            public int FrontFootTargetMinY;

            public float BackThighDeg;
            public float BackCalfDeg;
            public int BackFootTargetMinY;

            public float RightUpperDeg;
            public float RightLowerDeg;
            public float BatonDeg;
            public float BatonLengthScale;
            public bool AddSwingSmearArc;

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

        [MenuItem("Crow/Sprites/Bake Enemy Baton Attack Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            AttackFramePose[] poses = BuildSwingAttackPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleAttackFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"{poses[f].Label}:{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(AttackSheetRelPath));
            AssetDatabase.ImportAsset(AttackSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureAttackSheetImporter(AttackSheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyBatonAttackBaker] Baked 6-frame Overhead Swing Attack -> {AttackSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static AttackFramePose[] BuildSwingAttackPoses()
        {
            return new[]
            {
                // F1: Wind-up Start - Coils slightly back (-5 deg), raises baton up behind shoulder (-160 deg), left arm raised forward guard
                new AttackFramePose
                {
                    Label = "F1",
                    PelvisOffsetX = -1.0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = -5f,
                    RightShoulderAdvanceX = -0.8f,
                    FrontThighDeg = 18f,
                    FrontCalfDeg = 5f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -22f,
                    BackCalfDeg = -15f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = -62f,
                    RightLowerDeg = 158f,
                    BatonDeg = -160f,
                    BatonLengthScale = 1.30f,
                    AddSwingSmearArc = false,
                    LeftUpperDeg = 25f,
                    LeftLowerDeg = 85f
                },
                // F2: Overhead Telegraph Peak - Coils -8 deg, front foot lifted Y=2, long bat cocked high & back (-144 deg) safely inside frame
                new AttackFramePose
                {
                    Label = "F2",
                    PelvisOffsetX = -1.0f,
                    BodyDy = -0.5f,
                    TorsoPitchDeg = -8f,
                    RightShoulderAdvanceX = -1.2f,
                    FrontThighDeg = 32f,
                    FrontCalfDeg = -25f,
                    FrontFootTargetMinY = 2,
                    BackThighDeg = -28f,
                    BackCalfDeg = -22f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = -112f,
                    RightLowerDeg = -165f,
                    BatonDeg = -144f,
                    BatonLengthScale = 1.40f,
                    AddSwingSmearArc = false,
                    LeftUpperDeg = 38f,
                    LeftLowerDeg = 95f
                },
                // F3: Active Swing Peak + Arc Smear - Deep lunge (+1.0px, +16 deg torso), long bat whipped forward-down (+68 deg) + crisp overhead arc smear
                new AttackFramePose
                {
                    Label = "F3",
                    PelvisOffsetX = 1.0f,
                    BodyDy = -1.5f,
                    TorsoPitchDeg = 16f,
                    RightShoulderAdvanceX = 2.0f,
                    FrontThighDeg = 46f,
                    FrontCalfDeg = 12f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -46f,
                    BackCalfDeg = -42f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = 52f,
                    RightLowerDeg = 76f,
                    BatonDeg = 68f,
                    BatonLengthScale = 1.45f,
                    AddSwingSmearArc = true,
                    LeftUpperDeg = -64f,
                    LeftLowerDeg = -12f
                },
                // F4: Follow-through Downward Cleave - Deep lunge held, baton carries down to +40 deg past impact zone
                new AttackFramePose
                {
                    Label = "F4",
                    PelvisOffsetX = 1.5f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 14f,
                    RightShoulderAdvanceX = 1.2f,
                    FrontThighDeg = 46f,
                    FrontCalfDeg = 12f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -46f,
                    BackCalfDeg = -42f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = 36f,
                    RightLowerDeg = 50f,
                    BatonDeg = 40f,
                    BatonLengthScale = 1.38f,
                    AddSwingSmearArc = false,
                    LeftUpperDeg = -56f,
                    LeftLowerDeg = -4f
                },
                // F5: Recovery 1 - Stepping upright (+8 deg), pulling baton back toward ready hip (+50 deg), left arm returning forward
                new AttackFramePose
                {
                    Label = "F5",
                    PelvisOffsetX = 0.8f,
                    BodyDy = -0.5f,
                    TorsoPitchDeg = 8f,
                    RightShoulderAdvanceX = 0f,
                    FrontThighDeg = 28f,
                    FrontCalfDeg = 8f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -26f,
                    BackCalfDeg = -18f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = 2f,
                    RightLowerDeg = 44f,
                    BatonDeg = 50f,
                    BatonLengthScale = 1.30f,
                    AddSwingSmearArc = false,
                    LeftUpperDeg = -18f,
                    LeftLowerDeg = 55f
                },
                // F6: Recovery 2 / Combat Guard Return - Centered upright (+4 deg), hefty ready baton (+45 deg)
                new AttackFramePose
                {
                    Label = "F6",
                    PelvisOffsetX = 0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 4f,
                    RightShoulderAdvanceX = 0f,
                    FrontThighDeg = 16f,
                    FrontCalfDeg = 4f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -16f,
                    BackCalfDeg = -12f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = -14f,
                    RightLowerDeg = 32f,
                    BatonDeg = 45f,
                    BatonLengthScale = 1.25f,
                    AddSwingSmearArc = false,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 62f
                }
            };
        }

        private static string AssembleAttackFrame(Texture2D[] parts, AttackFramePose pose, out Color32[] outFrame)
        {
            const int PadY = 6;
            float torsoCCWDeg = -pose.TorsoPitchDeg;
            float centerX = 30.5f + pose.PelvisOffsetX;

            Vector2 baseHip = new Vector2(centerX, 26.0f + PadY);
            Vector2 frontHipPadded = new Vector2(baseHip.x + 0.5f, baseHip.y);
            Vector2 backHipPadded = new Vector2(baseHip.x - 0.5f, baseHip.y);

            // 1) Front (09/10) and Back (11/12) legs with 1px continuous outline
            Color32[] frontLegBuf = RenderTwoSegmentLimb(parts[8], ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg, parts[9], CalfLocalKnee, pose.FrontCalfDeg, frontHipPadded);
            Color32[] backLegBuf = RenderTwoSegmentLimb(parts[10], ThighLocalHip, ThighLocalKnee, pose.BackThighDeg, parts[11], CalfLocalKnee, pose.BackCalfDeg, backHipPadded);

            int frontMinPadded = GetMinOpaqueY(frontLegBuf);
            int backMinPadded = GetMinOpaqueY(backLegBuf);
            int frontShiftY = pose.FrontFootTargetMinY - frontMinPadded;
            int backShiftY = pose.BackFootTargetMinY - backMinPadded;

            ShiftBufferY(frontLegBuf, frontShiftY);
            ShiftBufferY(backLegBuf, backShiftY);

            int primaryShiftY = (pose.BackFootTargetMinY == 0 && pose.FrontFootTargetMinY > 0) ? backShiftY : Mathf.Min(frontShiftY, backShiftY);
            Vector2 waistWorld = new Vector2(centerX, baseHip.y + primaryShiftY + pose.BodyDy);
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.5f, waistWorld.y + 1.0f);
            Vector2 torsoPos = waistWorld;

            Vector2 frontShoulderLocal = TorsoLocalRightShoulderBase + new Vector2(pose.RightShoulderAdvanceX, 0f);
            Vector2 rightShoulderWorld = TransformLocalToWorld(frontShoulderLocal, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            Vector2 leftShoulderLocal = pose.LeftUpperDeg >= 20f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg <= -40f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            Color32[] buf = new Color32[FrameSize * FrameSize];

            // 2) Legs behind pelvis
            AlphaComposite(backLegBuf, buf);
            AlphaComposite(frontLegBuf, buf);

            // 3) Back Arm (Left arm 06/07 forward balance in F1~F2, whipped behind in F3~F4, recovering in F5~F6)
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

            // 6) Head (strictly 0-deg unrotated resting flush on collar)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos) + new Vector2(0.6f, -0.4f);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) 16px Baton held cleanly at rightHandWorld (+ curved swing smear arc in F3)
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);

            Color32[] batonLayer = new Color32[FrameSize * FrameSize];
            BlitScaledBaton(parts[7], batonLayer, BatonLocalGrip, rightHandWorld, pose.BatonDeg, pose.BatonLengthScale);
            FillInteriorOnePixelHoles(batonLayer);
            AddLayerOutline8(batonLayer, ColOutline);
            if (pose.AddSwingSmearArc)
            {
                AddOverheadSwingSmearArc(batonLayer, rightHandWorld, pose.BatonDeg, pose.BatonLengthScale);
            }
            AlphaComposite(batonLayer, buf);

            // 8) Front Right Arm with uninterrupted 1px #141215 separation outline over vest & baton grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);

            // Final grounding guarantee so lowest boot sole rests strictly on Y = 0
            int finalMinY = GetMinOpaqueY(buf);
            if (finalMinY < FrameSize && finalMinY != 0)
            {
                ShiftBufferY(buf, -finalMinY);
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

        private static void BlitScaledBaton(
            Texture2D src,
            Color32[] dst,
            Vector2 localPivot,
            Vector2 worldPivot,
            float degCCW,
            float lengthScale)
        {
            int srcW = src.width;
            int srcH = src.height;
            Color32[] srcPx = src.GetPixels32();

            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            float gripShiftY = 0.5f; // Shift grip closer to pommel so more shaft projects clearly beyond fist

            for (int dy = 0; dy < FrameSize; dy++)
            {
                for (int dx = 0; dx < FrameSize; dx++)
                {
                    float wx = dx + 0.5f - worldPivot.x;
                    float wy = dy + 0.5f - worldPivot.y;
                    float rotX = wx * cos + wy * sin;
                    float rotY = -wx * sin + wy * cos;

                    // Stretch along shaft axis (-Y from grip toward silver tip), preserving 2px pipe width
                    float scaledRotY = (rotY < 0f) ? (rotY / lengthScale) : rotY;
                    float lx = rotX + localPivot.x;
                    float ly = scaledRotY + localPivot.y + gripShiftY;

                    int sx = Mathf.FloorToInt(lx);
                    int sy = Mathf.FloorToInt(ly);
                    if (sx < 0 || sx >= srcW || sy < 0 || sy >= srcH) continue;

                    Color32 c = srcPx[sy * srcW + sx];
                    if (c.a <= 128) continue;
                    if (c.r <= 21 && c.g <= 19 && c.b <= 22 && c.r >= c.g && c.b >= c.g) continue;

                    c.a = 255;
                    dst[dy * FrameSize + dx] = c;
                }
            }
        }

        private static void AddOverheadSwingSmearArc(Color32[] batonBuf, Vector2 gripWorld, float impactBatonDegCCW, float lengthScale)
        {
            // Draw a crisp detached 1px motion trail curving UP and BACK from the extended baton tip/upper barrel
            float tipRadius = 12.5f * lengthScale;
            float midRadius = 9.0f * lengthScale;

            void PlotArc(float startDeg, float endDeg, float radius, int steps)
            {
                for (int s = 0; s < steps; s++)
                {
                    float t = (steps <= 1) ? 0f : (float)s / (steps - 1);
                    float deg = Mathf.Lerp(startDeg, endDeg, t);
                    float rad = deg * Mathf.Deg2Rad;
                    int px = Mathf.RoundToInt(gripWorld.x + radius * Mathf.Sin(rad));
                    int py = Mathf.RoundToInt(gripWorld.y - radius * Mathf.Cos(rad));

                    if (px < 1 || px >= FrameSize - 1 || py < 1 || py >= FrameSize - 1) continue;
                    if (batonBuf[py * FrameSize + px].a >= 128) continue;

                    Color32 col = t < 0.35f ? ColSmearBright : (t < 0.72f ? ColSmearMid : ColSmearTail);
                    batonBuf[py * FrameSize + px] = col;
                }
            }

            // Start 14 deg above impact baton so there is a clean 2px air gap above the baton shaft
            PlotArc(impactBatonDegCCW + 14f, impactBatonDegCCW + 56f, tipRadius, 13);
            PlotArc(impactBatonDegCCW + 18f, impactBatonDegCCW + 44f, midRadius, 8);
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

        private static void AddLayerOutline8(Color32[] layer, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx8 = { -1, 1, 0, 0, -1, 1, -1, 1 };
            int[] dy8 = { 0, 0, -1, 1, -1, -1, 1, 1 };

            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    int idx = y * FrameSize + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        if (snapshot[(y + dy8[k]) * FrameSize + (x + dx8[k])].a >= 128)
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
        private static void ConfigureAttackSheetImporter(string assetPath)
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
                    name = $"Enemy_Baton_Attack_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frames, AttackFramePose[] poses)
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

            // Vertical cell dividers & F1~F6 labels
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
