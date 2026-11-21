using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Death spritesheet baker for Enemy_Shield (Heavy Riot Shield Trooper).
    /// Matches 6-frame backward collapse (F1 HitImpact, F2 KneeBuckle, F3 Collapse + Shield Slip,
    /// F4 GroundSlam, F5 Settle, F6 DeadHold) with closed/hidden eyes on F3~F6 and fallen tower shield.
    /// Outputs Enemy_Shield_Death.png (384x64, PPU=64, Point) and 4x preview_shield_death_v1.png (1536x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyShieldDeathBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const int SheetHeight = FrameSize;             // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const int PadW = 96;
        private const int PadH = 96;
        private const int PadOffsetX = 20;
        private const int PadOffsetY = 20;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Shield/Parts";
        private const string DeathSheetRelPath = "Assets/Sprites/Enemies/Shield/Sheets/Enemy_Shield_Death.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Shield/preview_shield_death_v1.png";

        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulderMid = new Vector2(28.5f, 37.2f);
        private static readonly Vector2 TorsoLocalRightShoulderFwd = new Vector2(33.0f, 37.2f);
        private static readonly Vector2 TorsoLocalRightShoulderBack = new Vector2(28.0f, 36.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(33.5f, 36.8f);
        private static readonly Vector2 TorsoLocalLeftShoulderMid = new Vector2(32.5f, 36.8f);
        private static readonly Vector2 TorsoLocalLeftShoulderBack = new Vector2(28.0f, 36.2f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 ShieldLocalGrip = new Vector2(27.0f, 32.0f);

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);
        private static readonly Color32 ColSkinShadow = new Color32(0xAE, 0x70, 0x47, 0xFF);
        private static readonly Color32 ColSparkRed = new Color32(0xA3, 0x16, 0x21, 0xFF);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        private enum ShoulderMode
        {
            Back,
            Mid,
            Fwd
        }

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct DeathPose
        {
            public string Label;
            public float PelvisX;
            public float PelvisY;
            public float TorsoDeg;
            public float HeadDeg;
            public Vector2 HeadNudge;
            public float HeadLift;

            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;

            public float RightArmUpDeg;
            public float RightArmLoDeg;
            public ShoulderMode RightShoulderMode;

            public float LeftArmUpDeg;
            public float LeftArmLoDeg;
            public ShoulderMode LeftShoulderMode;
            public bool HideLeftArm;

            public float ShieldDeg;
            public bool ShieldDetached;
            public bool ShieldBehindBody;
            public Vector2 ShieldWorldPos;
            public bool ShieldGrounded;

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
            "08_Shield.png",
            "09_Leg_Front_Thigh.png",
            "10_Leg_Front_Calf.png",
            "11_Leg_Back_Thigh.png",
            "12_Leg_Back_Calf.png"
        };

        [MenuItem("Crow/Sprites/Bake Enemy Shield Death Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            DeathPose[] poses = BuildDeathPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                frameBuffers[f] = RenderDeathFrame(diskParts, poses[f], out string metrics);
                BlitFrameToSheet(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"F{f + 1}({poses[f].Label}):{metrics}");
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

            Debug.Log($"[EnemyShieldDeathBaker] Baked 6-frame Death -> {DeathSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static DeathPose[] BuildDeathPoses()
        {
            return new[]
            {
                // F1: HitImpact (fatal strike sparks behind neck/back, staggered back -12 deg, shield dropping open)
                new DeathPose
                {
                    Label = "F1",
                    PelvisX = 26f,
                    PelvisY = 23f,
                    TorsoDeg = -12f,
                    HeadDeg = 0f,
                    HeadNudge = new Vector2(-1.0f, 0f),
                    HeadLift = 0f,
                    FrontThighDeg = 26f,
                    FrontCalfDeg = 6f,
                    BackThighDeg = -28f,
                    BackCalfDeg = -28f,
                    RightArmUpDeg = 18f,
                    RightArmLoDeg = 68f,
                    RightShoulderMode = ShoulderMode.Mid,
                    LeftArmUpDeg = 22f,
                    LeftArmLoDeg = 76f,
                    LeftShoulderMode = ShoulderMode.Mid,
                    HideLeftArm = false,
                    ShieldDeg = -14f,
                    ShieldDetached = false,
                    ShieldBehindBody = false,
                    HasHitSparks = true
                },
                // F2: KneeBuckle (knees buckle down, torso reeling back -20 deg, shield tipping forward out of grasp)
                new DeathPose
                {
                    Label = "F2",
                    PelvisX = 25f,
                    PelvisY = 17f,
                    TorsoDeg = -20f,
                    HeadDeg = 0f,
                    HeadNudge = new Vector2(-0.5f, 0f),
                    HeadLift = 0f,
                    FrontThighDeg = 48f,
                    FrontCalfDeg = -45f,
                    BackThighDeg = 25f,
                    BackCalfDeg = -55f,
                    RightArmUpDeg = 8f,
                    RightArmLoDeg = 44f,
                    RightShoulderMode = ShoulderMode.Mid,
                    LeftArmUpDeg = -8f,
                    LeftArmLoDeg = 48f,
                    LeftShoulderMode = ShoulderMode.Mid,
                    HideLeftArm = false,
                    ShieldDeg = -32f,
                    ShieldDetached = true,
                    ShieldBehindBody = true,
                    ShieldWorldPos = new Vector2(36f, 22f),
                    ShieldGrounded = true,
                    HasHitSparks = false
                },
                // F3: Collapse (collapsing backward -46 deg, closed eyes, heavy shield toppling steeply forward)
                new DeathPose
                {
                    Label = "F3",
                    PelvisX = 22f,
                    PelvisY = 9f,
                    TorsoDeg = -46f,
                    HeadDeg = -26f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -0.8f,
                    FrontThighDeg = 72f,
                    FrontCalfDeg = -75f,
                    BackThighDeg = 55f,
                    BackCalfDeg = -80f,
                    RightArmUpDeg = 32f,
                    RightArmLoDeg = 72f,
                    RightShoulderMode = ShoulderMode.Mid,
                    LeftArmUpDeg = -55f,
                    LeftArmLoDeg = -15f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = false,
                    ShieldDeg = -58f,
                    ShieldDetached = true,
                    ShieldBehindBody = true,
                    ShieldWorldPos = new Vector2(36f, 11f),
                    ShieldGrounded = true,
                    HasHitSparks = false
                },
                // F4: GroundSlam (back slams toward ground -74 deg, shield clattering sideways behind thighs/shins)
                new DeathPose
                {
                    Label = "F4",
                    PelvisX = 21f,
                    PelvisY = 4f,
                    TorsoDeg = -74f,
                    HeadDeg = -52f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.0f,
                    FrontThighDeg = 130f,
                    FrontCalfDeg = 18f,
                    BackThighDeg = 85f,
                    BackCalfDeg = 90f,
                    RightArmUpDeg = 68f,
                    RightArmLoDeg = 62f,
                    RightShoulderMode = ShoulderMode.Fwd,
                    LeftArmUpDeg = -118f,
                    LeftArmLoDeg = -105f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = false,
                    ShieldDeg = -74f,
                    ShieldDetached = true,
                    ShieldBehindBody = true,
                    ShieldWorldPos = new Vector2(31f, 8f),
                    ShieldGrounded = true,
                    HasHitSparks = false
                },
                // F5: Settle (nearly flat supine -88 deg, shield settled propped flat behind thighs/calves)
                new DeathPose
                {
                    Label = "F5",
                    PelvisX = 20f,
                    PelvisY = 3f,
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
                    RightShoulderMode = ShoulderMode.Fwd,
                    LeftArmUpDeg = -155f,
                    LeftArmLoDeg = -155f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = true,
                    ShieldDeg = -78f,
                    ShieldDetached = true,
                    ShieldBehindBody = true,
                    ShieldWorldPos = new Vector2(30f, 7f),
                    ShieldGrounded = true,
                    HasHitSparks = false
                },
                // F6: DeadHold (flat supine corpse -90 deg, closed eyes, dropped tower shield resting behind corpse)
                new DeathPose
                {
                    Label = "F6",
                    PelvisX = 20f,
                    PelvisY = 3f,
                    TorsoDeg = -90f,
                    HeadDeg = -78f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.3f,
                    FrontThighDeg = 82f,
                    FrontCalfDeg = 91f,
                    BackThighDeg = 84f,
                    BackCalfDeg = 93f,
                    RightArmUpDeg = 86f,
                    RightArmLoDeg = 80f,
                    RightShoulderMode = ShoulderMode.Fwd,
                    LeftArmUpDeg = -155f,
                    LeftArmLoDeg = -155f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = true,
                    ShieldDeg = -80f,
                    ShieldDetached = true,
                    ShieldBehindBody = true,
                    ShieldWorldPos = new Vector2(30f, 7f),
                    ShieldGrounded = true,
                    HasHitSparks = false
                }
            };
        }

        private static Color32[] RenderDeathFrame(Texture2D[] parts, DeathPose pose, out string metrics)
        {
            Color32[] charBuf = new Color32[PadW * PadH];
            Color32[] shieldBuf = new Color32[PadW * PadH];
            Color32[] sparkBuf = new Color32[PadW * PadH];

            Vector2 pelvisWorld = new Vector2(pose.PelvisX + PadOffsetX, pose.PelvisY + PadOffsetY);
            float torsoCCWDeg = -pose.TorsoDeg;

            Vector2 waistWorld = pelvisWorld + new Vector2(0f, -0.5f);
            Vector2 rightShoulderLocal = SelectRightShoulderLocal(pose.RightShoulderMode);
            Vector2 leftShoulderLocal = SelectLeftShoulderLocal(pose.LeftShoulderMode);

            Vector2 rightShoulderWorld = TransformLocalToWorld(rightShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            // 1) Back leg
            Vector2 backHipWorld = pelvisWorld + new Vector2(-0.8f, -1.5f);
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts[10], charBuf, PadW, PadH, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts[11], charBuf, PadW, PadH, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            // 2) Back left arm
            if (!pose.HideLeftArm)
            {
                Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftArmUpDeg);
                Color32[] leftArmLayer = new Color32[PadW * PadH];
                BlitRotatedPart(parts[5], leftArmLayer, PadW, PadH, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftArmUpDeg, PartFilter.StripOutline);
                BlitRotatedPart(parts[6], leftArmLayer, PadW, PadH, ArmLoLocalElbow, leftElbowWorld, pose.LeftArmLoDeg, PartFilter.StripOutline);
                AddLayerOutline(leftArmLayer, PadW, PadH, ColOutline);
                AlphaComposite(leftArmLayer, charBuf, PadW, PadH);
            }

            // 3) Pelvis
            float pelvisCCWDeg = torsoCCWDeg * 0.65f;
            BlitRotatedPart(parts[2], charBuf, PadW, PadH, PelvisLocalBelt, pelvisWorld, pelvisCCWDeg);

            // 4) Front leg
            Vector2 frontHipWorld = pelvisWorld + new Vector2(0.8f, -1.5f);
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts[8], charBuf, PadW, PadH, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts[9], charBuf, PadW, PadH, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            // 5) Torso
            Color32[] torsoLayer = new Color32[PadW * PadH];
            BlitRotatedPart(parts[1], torsoLayer, PadW, PadH, TorsoLocalWaist, waistWorld, torsoCCWDeg);
            FillInteriorOnePixelHoles(torsoLayer, PadW, PadH);
            AlphaComposite(torsoLayer, charBuf, PadW, PadH);

            // 6) Head: F1~F2 0-deg upright; F3~F6 tilted backward with closed/hidden eye
            Vector2 neckAnchorWorld = TransformLocalToWorld(
                TorsoLocalNeck + new Vector2(0f, pose.HeadLift),
                TorsoLocalWaist,
                torsoCCWDeg,
                waistWorld) + pose.HeadNudge;

            if (Mathf.Abs(pose.HeadDeg) < 0.1f)
            {
                StampUnrotatedExact(parts[0], charBuf, PadW, PadH, HeadLocalBottomCenter, neckAnchorWorld);
            }
            else
            {
                float headCCWDeg = -pose.HeadDeg;
                Color32[] headLayer = new Color32[PadW * PadH];
                Texture2D closedEyeHead = BuildClosedEyeHeadTexture(parts[0]);
                BlitRotatedPart(closedEyeHead, headLayer, PadW, PadH, HeadLocalBottomCenter, neckAnchorWorld, headCCWDeg, PartFilter.None);
                UnityEngine.Object.DestroyImmediate(closedEyeHead);

                FillInteriorOnePixelHoles(headLayer, PadW, PadH);
                SealNonOutlinePerimeter(headLayer, PadW, PadH, ColOutline);
                AlphaComposite(headLayer, charBuf, PadW, PadH);
            }

            // 7) Front right arm & Shield (attached in F1, detached falling to ground in F2~F6)
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightArmUpDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightArmLoDeg);

            Color32[] frontArmLayer = new Color32[PadW * PadH];
            BlitRotatedPart(parts[3], frontArmLayer, PadW, PadH, ArmUpLocalShoulder, rightShoulderWorld, pose.RightArmUpDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, PadW, PadH, ArmLoLocalElbow, rightElbowWorld, pose.RightArmLoDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, PadW, PadH, ColOutline);
            AlphaComposite(frontArmLayer, charBuf, PadW, PadH);

            if (!pose.ShieldDetached)
            {
                BlitRotatedPart(parts[7], charBuf, PadW, PadH, ShieldLocalGrip, rightHandWorld + new Vector2(1.5f, 1.0f), pose.ShieldDeg);
            }
            else
            {
                Vector2 shieldPos = new Vector2(pose.ShieldWorldPos.x + PadOffsetX, pose.ShieldWorldPos.y + PadOffsetY);
                BlitRotatedPart(parts[7], shieldBuf, PadW, PadH, ShieldLocalGrip, shieldPos, pose.ShieldDeg, PartFilter.StripOutline);
                FillInteriorOnePixelHoles(shieldBuf, PadW, PadH);
                AddLayerOutline(shieldBuf, PadW, PadH, ColOutline);
            }

            FillInteriorOnePixelHoles(charBuf, PadW, PadH);

            // F1 crimson fatal hit sparks
            if (pose.HasHitSparks)
            {
                Vector2 hitOrigin = TransformLocalToWorld(new Vector2(27.0f, 34.0f), TorsoLocalWaist, torsoCCWDeg, waistWorld);
                int sx = Mathf.RoundToInt(hitOrigin.x);
                int sy = Mathf.RoundToInt(hitOrigin.y);
                PlotOpaquePixel(sparkBuf, PadW, PadH, sx - 2, sy + 2, ColSparkRed);
                PlotOpaquePixel(sparkBuf, PadW, PadH, sx - 3, sy + 2, ColSparkRed);
                PlotOpaquePixel(sparkBuf, PadW, PadH, sx - 3, sy - 2, ColSparkRed);
            }

            // Fit both body and detached shield inside [1..62] and ground at Y=0
            ComputeBounds(charBuf, PadW, PadH, out int cMinX, out int cMaxX, out int cMinY, out int cMaxY);
            ComputeBounds(shieldBuf, PadW, PadH, out int sMinX, out int sMaxX, out int sMinY, out int sMaxY);

            int combinedMinX = pose.ShieldDetached ? Mathf.Min(cMinX, sMinX) : cMinX;
            int combinedMaxX = pose.ShieldDetached ? Mathf.Max(cMaxX, sMaxX) : cMaxX;

            int shiftX = -PadOffsetX;
            int projMinX = combinedMinX + shiftX;
            int projMaxX = combinedMaxX + shiftX;
            if (projMinX < 1)
                shiftX += (1 - projMinX);
            else if (projMaxX > FrameSize - 2)
                shiftX -= (projMaxX - (FrameSize - 2));

            int charShiftY = -cMinY;
            int shieldShiftY = pose.ShieldGrounded ? (-sMinY) : charShiftY;

            Color32[] finalFrame = new Color32[FrameSize * FrameSize];
            if (pose.ShieldDetached && pose.ShieldBehindBody)
            {
                ShiftAndComposite(shieldBuf, PadW, PadH, finalFrame, FrameSize, FrameSize, shiftX, shieldShiftY);
                ShiftAndComposite(charBuf, PadW, PadH, finalFrame, FrameSize, FrameSize, shiftX, charShiftY);
            }
            else
            {
                ShiftAndComposite(charBuf, PadW, PadH, finalFrame, FrameSize, FrameSize, shiftX, charShiftY);
                if (pose.ShieldDetached)
                    ShiftAndComposite(shieldBuf, PadW, PadH, finalFrame, FrameSize, FrameSize, shiftX, shieldShiftY);
            }

            if (pose.HasHitSparks)
                ShiftAndComposite(sparkBuf, PadW, PadH, finalFrame, FrameSize, FrameSize, shiftX, charShiftY);

            ComputeBounds(finalFrame, FrameSize, FrameSize, out int fMinX, out int fMaxX, out int fMinY, out int fMaxY);
            if (fMinY != 0)
            {
                Color32[] grounded = new Color32[FrameSize * FrameSize];
                ShiftAndComposite(finalFrame, FrameSize, FrameSize, grounded, FrameSize, FrameSize, 0, -fMinY);
                finalFrame = grounded;
                ComputeBounds(finalFrame, FrameSize, FrameSize, out fMinX, out fMaxX, out fMinY, out fMaxY);
            }

            metrics = $"X=[{fMinX}..{fMaxX}] Y=[{fMinY}..{fMaxY}],W={fMaxX - fMinX + 1},H={fMaxY - fMinY + 1}";
            return finalFrame;
        }

        private static Texture2D BuildClosedEyeHeadTexture(Texture2D headTex)
        {
            Texture2D copy = new Texture2D(headTex.width, headTex.height, TextureFormat.RGBA32, false);
            copy.filterMode = FilterMode.Point;
            Color32[] px = headTex.GetPixels32();

            // Mask open eye sclera (31,33), pupil (32,33), and brow ridge (31..32,34) with skin shadow (#AE7047)
            int w = headTex.width;
            px[33 * w + 31] = ColSkinShadow;
            px[33 * w + 32] = ColSkinShadow;
            px[34 * w + 31] = ColSkinShadow;
            px[34 * w + 32] = ColSkinShadow;

            copy.SetPixels32(px);
            copy.Apply(false, false);
            return copy;
        }

        private static Vector2 SelectRightShoulderLocal(ShoulderMode mode)
        {
            switch (mode)
            {
                case ShoulderMode.Back: return TorsoLocalRightShoulderBack;
                case ShoulderMode.Fwd: return TorsoLocalRightShoulderFwd;
                default: return TorsoLocalRightShoulderMid;
            }
        }

        private static Vector2 SelectLeftShoulderLocal(ShoulderMode mode)
        {
            switch (mode)
            {
                case ShoulderMode.Back: return TorsoLocalLeftShoulderBack;
                case ShoulderMode.Fwd: return TorsoLocalLeftShoulderFwd;
                default: return TorsoLocalLeftShoulderMid;
            }
        }

        // =====================================================================
        // Helpers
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
            int dstW,
            int dstH,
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

            for (int dy = 0; dy < dstH; dy++)
            {
                for (int dx = 0; dx < dstW; dx++)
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
                    dst[dy * dstW + dx] = c;
                }
            }
        }

        private static void StampUnrotatedExact(Texture2D src, Color32[] dst, int dstW, int dstH, Vector2 localPivot, Vector2 worldPivot)
        {
            int srcW = src.width;
            int srcH = src.height;
            Color32[] srcPx = src.GetPixels32();

            int offsetX = Mathf.RoundToInt(worldPivot.x - localPivot.x);
            int offsetY = Mathf.RoundToInt(worldPivot.y - localPivot.y);

            for (int sy = 0; sy < srcH; sy++)
            {
                int dy = sy + offsetY;
                if (dy < 0 || dy >= dstH) continue;
                for (int sx = 0; sx < srcW; sx++)
                {
                    int dx = sx + offsetX;
                    if (dx < 0 || dx >= dstW) continue;
                    Color32 c = srcPx[sy * srcW + sx];
                    if (c.a <= 128) continue;
                    c.a = 255;
                    dst[dy * dstW + dx] = c;
                }
            }
        }

        private static void SealNonOutlinePerimeter(Color32[] layer, int w, int h, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nb = snapshot[(y + dy4[k]) * w + (x + dx4[k])];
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

        private static void AddLayerOutline(Color32[] layer, int w, int h, Color32 outlineCol)
        {
            Color32[] snapshot = (Color32[])layer.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (snapshot[idx].a >= 128) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        if (snapshot[(y + dy4[k]) * w + (x + dx4[k])].a >= 128)
                        {
                            layer[idx] = outlineCol;
                            break;
                        }
                    }
                }
            }
        }

        private static void AlphaComposite(Color32[] top, Color32[] bottom, int w, int h)
        {
            int total = w * h;
            for (int i = 0; i < total; i++)
            {
                if (top[i].a >= 128)
                {
                    Color32 c = top[i];
                    c.a = 255;
                    bottom[i] = c;
                }
            }
        }

        private static void FillInteriorOnePixelHoles(Color32[] buf, int w, int h)
        {
            Color32[] snapshot = (Color32[])buf.Clone();
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (snapshot[idx].a >= 128) continue;
                    Color32 up = snapshot[(y + 1) * w + x];
                    Color32 dn = snapshot[(y - 1) * w + x];
                    Color32 lf = snapshot[y * w + (x - 1)];
                    Color32 rt = snapshot[y * w + (x + 1)];
                    if (up.a >= 128 && dn.a >= 128 && lf.a >= 128 && rt.a >= 128)
                    {
                        buf[idx] = lf;
                    }
                }
            }
        }

        private static void PlotOpaquePixel(Color32[] buf, int w, int h, int x, int y, Color32 c)
        {
            if (x < 0 || x >= w || y < 0 || y >= h) return;
            c.a = 255;
            buf[y * w + x] = c;
        }

        private static void ComputeBounds(Color32[] buf, int w, int h, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = w; maxX = -1; minY = h; maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (buf[y * w + x].a < 128) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        private static void ShiftAndComposite(Color32[] src, int srcW, int srcH, Color32[] dst, int dstW, int dstH, int shiftX, int shiftY)
        {
            for (int sy = 0; sy < srcH; sy++)
            {
                int dy = sy + shiftY;
                if (dy < 0 || dy >= dstH) continue;
                for (int sx = 0; sx < srcW; sx++)
                {
                    int dx = sx + shiftX;
                    if (dx < 0 || dx >= dstW) continue;
                    Color32 c = src[sy * srcW + sx];
                    if (c.a < 128) continue;
                    c.a = 255;
                    dst[dy * dstW + dx] = c;
                }
            }
        }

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
                    name = $"Enemy_Shield_Death_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frames, DeathPose[] poses)
        {
            int cellW = FrameSize * PreviewScale;
            int pw = cellW * FrameCount;
            int ph = FrameSize * PreviewScale;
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
                int cellX = f * cellW;
                Color32[] frame = frames[f];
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
                                int dx = cellX + sx * PreviewScale + px;
                                preview[dy * pw + dx] = c;
                            }
                        }
                    }
                }
                if (f > 0)
                {
                    for (int y = 0; y < ph; y++) preview[y * pw + cellX] = dividerCol;
                }
                DrawLabel(preview, pw, ph, cellX + 10, ph - 24, poses[f].Label, labelCol, 3);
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

            SavePng(preview, pw, ph, ToAbsolutePath(PreviewRelPath));
        }

        private static void BlitFrameToSheet(Color32[] frame, Color32[] sheet, int dstOffsetX, int sheetW)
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
