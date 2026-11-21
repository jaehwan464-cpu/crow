using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame SMG Full-Auto Burst Shoot baker for Enemy_SMG.
    /// F1 Raise -> F2 Shouldered Aim Hold (Windup),
    /// F3..F6 Continuous Looping Full-Auto Burst (alternating muzzle blasts, cyclic shoulder recoil,
    /// multiple tumbling brass casings, and muzzle gunsmoke).
    /// Outputs Enemy_SMG_Attack.png (384x64, PPU=64, Point) and 4x preview_smg_attack_v1.png (1536x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemySmgAttackBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const int SheetHeight = FrameSize;             // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/SMG/Parts";
        private const string AttackSheetRelPath = "Assets/Sprites/Enemies/SMG/Sheets/Enemy_SMG_Attack.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/SMG/preview_smg_attack_v1.png";

        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.8f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(33.5f, 36.8f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);

        private static readonly Vector2 SmgLocalTriggerGrip = new Vector2(27.0f, 30.2f);
        private static readonly Vector2 SmgLocalForegrip = new Vector2(35.8f, 31.8f);
        private static readonly Vector2 SmgLocalMuzzleTip = new Vector2(41.5f, 32.5f);
        private static readonly Vector2 SmgLocalEjectionPort = new Vector2(31.2f, 33.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);
        private static readonly Color32 ColGloveBase = new Color32(0x2A, 0x2E, 0x36, 0xFF);
        private static readonly Color32 ColGloveDark = new Color32(0x1B, 0x1D, 0x22, 0xFF);
        private static readonly Color32 ColSkinBase = new Color32(0xD9, 0x98, 0x6A, 0xFF);

        // High-contrast automatic gunfire VFX palette
        private static readonly Color32 ColFlashCore = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        private static readonly Color32 ColFlashYellow = new Color32(0xFF, 0xEA, 0x6A, 0xFF);
        private static readonly Color32 ColFlashOrange = new Color32(0xFF, 0x7A, 0x1A, 0xFF);
        private static readonly Color32 ColShellBrass = new Color32(0xED, 0xC1, 0x56, 0xFF);
        private static readonly Color32 ColShellDark = new Color32(0x96, 0x70, 0x24, 0xFF);
        private static readonly Color32 ColSmokeLight = new Color32(0xC2, 0xCC, 0xDA, 0xFF);
        private static readonly Color32 ColSmokeDark = new Color32(0x76, 0x82, 0x94, 0xFF);

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct BurstFramePose
        {
            public string Label;
            public float BodyDx;
            public float BodyDy;
            public float TorsoPitchDeg;
            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;
            public Vector2 SmgGripOffset;
            public float SmgAngleCCW;
            public int FlashStage;  // 0=none, 1=blast A, 2=ember/afterflash, 3=blast B (wider)
            public int SmokeStage;  // 0=none, 1=light puff, 2=trailing smoke
            public int ShellStage;  // 0=none, 1=eject 1, 2=arc 1, 3=eject 2 + fall 1, 4=arc 2 + drop 1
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
            "08_SMG.png",
            "09_Leg_Front_Thigh.png",
            "10_Leg_Front_Calf.png",
            "11_Leg_Back_Thigh.png",
            "12_Leg_Back_Calf.png"
        };

        [MenuItem("Crow/Sprites/Bake Enemy SMG Attack Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            BurstFramePose[] poses = BuildBurstPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleBurstFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"F{f + 1}({poses[f].Label}):{metrics}");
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

            Debug.Log($"[EnemySmgAttackBaker] Baked 6-frame SMG Full-Auto Burst -> {AttackSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static BurstFramePose[] BuildBurstPoses()
        {
            return new[]
            {
                // F1: Windup 1 - Raising SMG from waist toward shouldered firing pocket
                new BurstFramePose
                {
                    Label = "F1",
                    BodyDx = 0.0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 3.5f,
                    FrontThighDeg = 19f,
                    FrontCalfDeg = 2f,
                    BackThighDeg = -21f,
                    BackCalfDeg = -6f,
                    SmgGripOffset = new Vector2(1.4f, 6.7f),
                    SmgAngleCCW = -9.0f,
                    FlashStage = 0,
                    SmokeStage = 0,
                    ShellStage = 0
                },
                // F2: Windup 2 - Shouldered Level Aim Hold (braced stance leaning into stock)
                new BurstFramePose
                {
                    Label = "F2",
                    BodyDx = 0.5f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 6.5f,
                    FrontThighDeg = 23f,
                    FrontCalfDeg = 0f,
                    BackThighDeg = -23f,
                    BackCalfDeg = -8f,
                    SmgGripOffset = new Vector2(2.3f, 8.2f),
                    SmgAngleCCW = 0.0f,
                    FlashStage = 0,
                    SmokeStage = 0,
                    ShellStage = 0
                },
                // F3: Continuous Auto Fire Frame 1 (Long Cone Blast + rapid jitter recoil + casing stream)
                new BurstFramePose
                {
                    Label = "F3",
                    BodyDx = -0.8f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 3.0f,
                    FrontThighDeg = 20f,
                    FrontCalfDeg = 1f,
                    BackThighDeg = -23f,
                    BackCalfDeg = -7f,
                    SmgGripOffset = new Vector2(1.4f, 8.4f),
                    SmgAngleCCW = 2.0f,
                    FlashStage = 1,
                    SmokeStage = 1,
                    ShellStage = 1
                },
                // F4: Continuous Auto Fire Frame 2 (Dense Starburst + Tracer Streak + vibrating kick + casing stream)
                new BurstFramePose
                {
                    Label = "F4",
                    BodyDx = -0.5f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 2.2f,
                    FrontThighDeg = 19f,
                    FrontCalfDeg = 1f,
                    BackThighDeg = -23f,
                    BackCalfDeg = -7f,
                    SmgGripOffset = new Vector2(1.6f, 8.6f),
                    SmgAngleCCW = 3.5f,
                    FlashStage = 2,
                    SmokeStage = 2,
                    ShellStage = 2
                },
                // F5: Continuous Auto Fire Frame 3 (Wide Vertical Flare Blast + sustained brace + casing stream)
                new BurstFramePose
                {
                    Label = "F5",
                    BodyDx = -1.0f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 2.5f,
                    FrontThighDeg = 19f,
                    FrontCalfDeg = 1f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -7f,
                    SmgGripOffset = new Vector2(1.3f, 8.5f),
                    SmgAngleCCW = 1.5f,
                    FlashStage = 3,
                    SmokeStage = 1,
                    ShellStage = 3
                },
                // F6: Continuous Auto Fire Frame 4 (Piercing Needle Flash + Tracer + jitter reset loop -> F3)
                new BurstFramePose
                {
                    Label = "F6",
                    BodyDx = -0.6f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 2.0f,
                    FrontThighDeg = 20f,
                    FrontCalfDeg = 1f,
                    BackThighDeg = -23f,
                    BackCalfDeg = -7f,
                    SmgGripOffset = new Vector2(1.5f, 8.7f),
                    SmgAngleCCW = 4.0f,
                    FlashStage = 4,
                    SmokeStage = 2,
                    ShellStage = 4
                }
            };
        }

        private static string AssembleBurstFrame(Texture2D[] parts, BurstFramePose pose, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];

            float torsoCCWDeg = -pose.TorsoPitchDeg;
            Vector2 pelvisWorld = new Vector2(31.0f, 26.5f + pose.BodyDy);
            Vector2 waistWorld = new Vector2(31.0f + pose.BodyDx, pelvisWorld.y + 0.5f);
            Vector2 torsoPos = waistWorld;

            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // Solve ergonomic 2-bone elbow-down IK for both hands holding the shouldered SMG
            Vector2 smgGripTarget = torsoPos + pose.SmgGripOffset;
            SolveElbowDownTwoBoneIK(
                rightShoulderWorld,
                smgGripTarget,
                6.8f,
                7.2f,
                bendSign: -1f,
                out float rightUpperDeg,
                out float rightLowerDeg,
                out Vector2 rightElbowWorld);

            Vector2 smgForegripTarget = TransformLocalToWorld(SmgLocalForegrip + new Vector2(-0.2f, -0.6f), SmgLocalTriggerGrip, pose.SmgAngleCCW, smgGripTarget);
            SolveElbowDownTwoBoneIK(
                leftShoulderWorld,
                smgForegripTarget,
                6.8f,
                7.2f,
                bendSign: -1f,
                out float leftUpperDeg,
                out float leftLowerDeg,
                out Vector2 leftElbowWorld);

            // 1) Back leg
            Vector2 backHipWorld = pelvisWorld + new Vector2(-1.6f, -2.0f);
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            // 2) Support Left arm behind torso/handguard
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, leftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, leftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // 3) Slim Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.35f);

            // 4) Front leg
            Vector2 frontHipWorld = pelvisWorld + new Vector2(1.8f, -2.0f);
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            // 5) Slim Torso
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 6) Head (strictly 0-deg unrotated looking straight down sights)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) Shouldered SMG + left gloved support hand cupping handguard
            BlitRotatedPart(parts[7], buf, SmgLocalTriggerGrip, smgGripTarget, pose.SmgAngleCCW);

            Color32[] leftCupHandLayer = new Color32[FrameSize * FrameSize];
            DrawSupportGloveCap(leftCupHandLayer, Mathf.RoundToInt(smgForegripTarget.x), Mathf.RoundToInt(smgForegripTarget.y));
            AddLayerOutline(leftCupHandLayer, ColOutline);
            AlphaComposite(leftCupHandLayer, buf);

            // 8) Front right shooting arm gripping rear pistol handle
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, rightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, rightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            // 9) Rapid-fire Burst VFX: alternating muzzle flashes, smoke & continuous flying brass casings
            Vector2 muzzleWorld = TransformLocalToWorld(SmgLocalMuzzleTip, SmgLocalTriggerGrip, pose.SmgAngleCCW, smgGripTarget);
            Vector2 ejectWorld = TransformLocalToWorld(SmgLocalEjectionPort, SmgLocalTriggerGrip, pose.SmgAngleCCW, smgGripTarget);

            if (pose.FlashStage > 0)
            {
                DrawSmgMuzzleFlash(buf, muzzleWorld, pose.FlashStage);
            }
            if (pose.SmokeStage > 0)
            {
                DrawMuzzleSmoke(buf, muzzleWorld, pose.SmokeStage);
            }
            if (pose.ShellStage > 0)
            {
                DrawBurstBrassCasings(buf, ejectWorld, pose.ShellStage);
            }

            FillInteriorOnePixelHoles(buf);
            GroundCharacterFeetOnlyToY0(buf, out int minX, out int maxX, out int minY, out int maxY, out string muzzleInfo, muzzleWorld);

            outFrame = buf;
            return $"X=[{minX}..{maxX}] Y=[{minY}..{maxY}],W={maxX - minX + 1},H={maxY - minY + 1},Muzzle=({muzzleInfo})";
        }

        private static void DrawSmgMuzzleFlash(Color32[] buf, Vector2 muzzleWorld, int stage)
        {
            int mx = Mathf.RoundToInt(muzzleWorld.x) + 1;
            int my = Mathf.RoundToInt(muzzleWorld.y);

            if (stage == 1)
            {
                // Stage 1: Long blazing cone flash + vertical spark prongs
                Plot(buf, mx + 6, my, ColFlashOrange);
                Plot(buf, mx + 7, my, ColFlashOrange);
                Plot(buf, mx + 8, my, ColFlashOrange);
                Plot(buf, mx + 5, my + 1, ColFlashOrange);
                Plot(buf, mx + 5, my - 1, ColFlashOrange);
                Plot(buf, mx + 2, my + 3, ColFlashOrange);
                Plot(buf, mx + 2, my - 3, ColFlashOrange);

                Plot(buf, mx + 3, my + 1, ColFlashYellow);
                Plot(buf, mx + 3, my - 1, ColFlashYellow);
                Plot(buf, mx + 4, my, ColFlashYellow);
                Plot(buf, mx + 5, my, ColFlashYellow);
                Plot(buf, mx + 1, my + 2, ColFlashYellow);
                Plot(buf, mx + 1, my - 2, ColFlashYellow);

                Plot(buf, mx, my, ColFlashCore);
                Plot(buf, mx + 1, my, ColFlashCore);
                Plot(buf, mx + 2, my, ColFlashCore);
                Plot(buf, mx + 3, my, ColFlashCore);
                Plot(buf, mx + 1, my + 1, ColFlashCore);
                Plot(buf, mx + 1, my - 1, ColFlashCore);
            }
            else if (stage == 2)
            {
                // Stage 2: Tight intense starburst + forward bullet tracer streak (continuous full-auto fire!)
                Plot(buf, mx + 10, my, ColFlashYellow);
                Plot(buf, mx + 11, my, ColFlashCore);
                Plot(buf, mx + 12, my, ColFlashYellow);

                Plot(buf, mx + 4, my, ColFlashOrange);
                Plot(buf, mx + 5, my, ColFlashOrange);
                Plot(buf, mx + 3, my + 2, ColFlashOrange);
                Plot(buf, mx + 3, my - 2, ColFlashOrange);
                Plot(buf, mx + 1, my + 3, ColFlashOrange);
                Plot(buf, mx + 1, my - 3, ColFlashOrange);

                Plot(buf, mx + 2, my + 1, ColFlashYellow);
                Plot(buf, mx + 2, my - 1, ColFlashYellow);
                Plot(buf, mx + 3, my, ColFlashYellow);
                Plot(buf, mx + 1, my + 2, ColFlashYellow);
                Plot(buf, mx + 1, my - 2, ColFlashYellow);

                Plot(buf, mx, my, ColFlashCore);
                Plot(buf, mx + 1, my, ColFlashCore);
                Plot(buf, mx + 2, my, ColFlashCore);
                Plot(buf, mx + 1, my + 1, ColFlashCore);
                Plot(buf, mx + 1, my - 1, ColFlashCore);
            }
            else if (stage == 3)
            {
                // Stage 3: Wide X-star flare blast
                Plot(buf, mx + 7, my, ColFlashOrange);
                Plot(buf, mx + 8, my, ColFlashOrange);
                Plot(buf, mx + 5, my + 2, ColFlashOrange);
                Plot(buf, mx + 5, my - 2, ColFlashOrange);
                Plot(buf, mx + 1, my + 4, ColFlashOrange);
                Plot(buf, mx + 1, my - 4, ColFlashOrange);
                Plot(buf, mx + 3, my + 2, ColFlashOrange);
                Plot(buf, mx + 3, my - 2, ColFlashOrange);

                Plot(buf, mx + 4, my + 1, ColFlashYellow);
                Plot(buf, mx + 4, my - 1, ColFlashYellow);
                Plot(buf, mx + 5, my, ColFlashYellow);
                Plot(buf, mx + 6, my, ColFlashYellow);
                Plot(buf, mx + 2, my + 2, ColFlashYellow);
                Plot(buf, mx + 2, my - 2, ColFlashYellow);

                Plot(buf, mx, my, ColFlashCore);
                Plot(buf, mx + 1, my, ColFlashCore);
                Plot(buf, mx + 2, my, ColFlashCore);
                Plot(buf, mx + 3, my, ColFlashCore);
                Plot(buf, mx + 2, my + 1, ColFlashCore);
                Plot(buf, mx + 2, my - 1, ColFlashCore);
            }
            else if (stage == 4)
            {
                // Stage 4: Sharp spear flash + staggered upper bullet tracer streak
                Plot(buf, mx + 11, my + 1, ColFlashYellow);
                Plot(buf, mx + 12, my + 1, ColFlashCore);

                Plot(buf, mx + 6, my, ColFlashOrange);
                Plot(buf, mx + 7, my, ColFlashOrange);
                Plot(buf, mx + 4, my + 1, ColFlashOrange);
                Plot(buf, mx + 4, my - 1, ColFlashOrange);
                Plot(buf, mx + 2, my + 2, ColFlashOrange);
                Plot(buf, mx + 2, my - 2, ColFlashOrange);

                Plot(buf, mx + 3, my + 1, ColFlashYellow);
                Plot(buf, mx + 3, my - 1, ColFlashYellow);
                Plot(buf, mx + 4, my, ColFlashYellow);
                Plot(buf, mx + 5, my, ColFlashYellow);

                Plot(buf, mx, my, ColFlashCore);
                Plot(buf, mx + 1, my, ColFlashCore);
                Plot(buf, mx + 2, my, ColFlashCore);
                Plot(buf, mx + 1, my + 1, ColFlashCore);
                Plot(buf, mx + 1, my - 1, ColFlashCore);
            }
        }

        private static void DrawMuzzleSmoke(Color32[] buf, Vector2 muzzleWorld, int stage)
        {
            int mx = Mathf.RoundToInt(muzzleWorld.x) + 1;
            int my = Mathf.RoundToInt(muzzleWorld.y);

            if (stage == 1)
            {
                Plot(buf, mx + 2, my + 3, ColSmokeLight);
                Plot(buf, mx + 3, my + 3, ColSmokeLight);
                Plot(buf, mx + 4, my + 4, ColSmokeDark);
            }
            else if (stage == 2)
            {
                Plot(buf, mx + 1, my + 3, ColSmokeLight);
                Plot(buf, mx + 3, my + 4, ColSmokeLight);
                Plot(buf, mx + 4, my + 5, ColSmokeDark);
                Plot(buf, mx + 6, my + 4, ColSmokeDark);
            }
        }

        private static void DrawBurstBrassCasings(Color32[] buf, Vector2 ejectWorld, int stage)
        {
            int ex = Mathf.RoundToInt(ejectWorld.x);
            int ey = Mathf.RoundToInt(ejectWorld.y);

            // Compact, unmistakable brass casings ejecting directly out of the SMG ejection port
            // above the receiver/handguard (clean open sky ahead of face, never floating over head/beanie)
            if (stage == 1)
            {
                // Casing #1 popping cleanly up from ejection port
                Plot(buf, ex + 1, ey + 2, ColShellBrass); Plot(buf, ex + 1, ey + 3, ColShellDark);
            }
            else if (stage == 2)
            {
                // Casing #1 spinning horizontally right above handguard
                Plot(buf, ex + 3, ey + 5, ColShellBrass); Plot(buf, ex + 4, ey + 5, ColShellDark);
            }
            else if (stage == 3)
            {
                // Casing #2 popping out of ejection port + Casing #1 starting to drop ahead of handguard
                Plot(buf, ex + 1, ey + 2, ColShellBrass); Plot(buf, ex + 1, ey + 3, ColShellDark);
                Plot(buf, ex + 5, ey + 4, ColShellBrass); Plot(buf, ex + 5, ey + 3, ColShellDark);
            }
            else if (stage == 4)
            {
                // Casing #2 tumbling over handguard + Casing #1 dropping below barrel level
                Plot(buf, ex + 3, ey + 5, ColShellBrass); Plot(buf, ex + 4, ey + 5, ColShellDark);
                Plot(buf, ex + 6, ey - 7, ColShellBrass); Plot(buf, ex + 6, ey - 8, ColShellDark);
            }
        }

        private static void DrawSupportGloveCap(Color32[] layer, int cx, int cy)
        {
            SetPixelSafe(layer, cx, cy, ColGloveBase);
            SetPixelSafe(layer, cx + 1, cy, ColGloveBase);
            SetPixelSafe(layer, cx, cy - 1, ColGloveDark);
            SetPixelSafe(layer, cx + 1, cy - 1, ColGloveDark);
            SetPixelSafe(layer, cx - 1, cy - 1, ColSkinBase);
        }

        private static void SetPixelSafe(Color32[] layer, int x, int y, Color32 col)
        {
            if (x >= 0 && x < FrameSize && y >= 0 && y < FrameSize)
            {
                layer[y * FrameSize + x] = col;
            }
        }

        private static void SolveElbowDownTwoBoneIK(
            Vector2 shoulderWorld,
            Vector2 handTarget,
            float L1,
            float L2,
            float bendSign,
            out float upperDegCCW,
            out float lowerDegCCW,
            out Vector2 elbowWorld)
        {
            Vector2 d = handTarget - shoulderWorld;
            float dist = d.magnitude;
            float maxReach = L1 + L2 - 0.1f;
            float minReach = Mathf.Abs(L1 - L2) + 0.1f;
            float r = Mathf.Clamp(dist, minReach, maxReach);

            float dirDeg = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float cosA = Mathf.Clamp((L1 * L1 + r * r - L2 * L2) / (2f * L1 * r), -1f, 1f);
            float angleA = Mathf.Acos(cosA) * Mathf.Rad2Deg;

            float upperWorldAngleDeg = dirDeg + bendSign * angleA;
            upperDegCCW = upperWorldAngleDeg + 90f;

            elbowWorld = ComputeJointChild(shoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, upperDegCCW);
            Vector2 forearmVec = handTarget - elbowWorld;
            float lowerWorldAngleDeg = Mathf.Atan2(forearmVec.y, forearmVec.x) * Mathf.Rad2Deg;
            lowerDegCCW = lowerWorldAngleDeg + 90f;
        }

        private static void Plot(Color32[] buf, int x, int y, Color32 col)
        {
            if (x >= 0 && x < FrameSize && y >= 0 && y < FrameSize)
            {
                buf[y * FrameSize + x] = col;
            }
        }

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

        private static void GroundCharacterFeetOnlyToY0(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY, out string muzzleInfo, Vector2 muzzleWorld)
        {
            int curMinY = FrameSize;
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (buf[y * FrameSize + x].a >= 128)
                    {
                        curMinY = y;
                        goto FoundMin;
                    }
                }
            }
            FoundMin:
            int shiftY = (curMinY < FrameSize && curMinY != 0) ? -curMinY : 0;
            if (shiftY != 0)
            {
                Color32[] shifted = new Color32[FrameSize * FrameSize];
                for (int y = 0; y < FrameSize; y++)
                {
                    int ny = y + shiftY;
                    if (ny < 0 || ny >= FrameSize) continue;
                    Array.Copy(buf, y * FrameSize, shifted, ny * FrameSize, FrameSize);
                }
                Array.Copy(shifted, buf, buf.Length);
            }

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

            muzzleInfo = $"{Mathf.RoundToInt(muzzleWorld.x)},{Mathf.RoundToInt(muzzleWorld.y) + shiftY}";
        }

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
                    name = $"Enemy_SMG_Attack_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frames, BurstFramePose[] poses)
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
