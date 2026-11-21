using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Pistol Shoot (Windup Draw -> Two-Handed Aim -> Muzzle Blast -> Recoil & Brass Eject ->
    /// Sight Recovery -> Follow-Through) baker for Enemy_Pistol (Slum Pistol Enemy).
    /// Strictly loads the finalized 12 slim Knife-proportioned parts from Assets/Sprites/Enemies/Pistol/Parts/,
    /// outputs Enemy_Pistol_Attack.png (384x64, PPU=64, Point, Pivot (0.5, 0))
    /// and a 4x preview at preview_pistol_attack_v1.png (1536x256).
    /// Stationary pelvis/feet alignment prevents sliding during Idle <-> Windup <-> Attack transitions.
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyPistolAttackBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const int SheetHeight = FrameSize;             // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Pistol/Parts";
        private const string AttackSheetRelPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Attack.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Pistol/preview_pistol_attack_v1.png";

        // Exact part-local pivots locked to slim EnemyPistolPartsGenerator v2
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.8f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(34.5f, 37.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 PistolLocalGrip = new Vector2(28.5f, 38.8f);
        private static readonly Vector2 PistolLocalMuzzleTip = new Vector2(32.5f, 32.0f);
        private static readonly Vector2 PistolLocalEjectionPort = new Vector2(32.5f, 37.5f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        // Locked VFX palette
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);    // #141215
        private static readonly Color32 ColFlashCore = new Color32(0xFF, 0xFF, 0xFF, 0xFF);  // #FFFFFF
        private static readonly Color32 ColFlashYellow = new Color32(0xFF, 0xE8, 0x66, 0xFF);// #FFE866
        private static readonly Color32 ColFlashOrange = new Color32(0xFF, 0x7B, 0x1C, 0xFF);// #FF7B1C
        private static readonly Color32 ColShellBrass = new Color32(0xE8, 0xBD, 0x58, 0xFF); // #E8BD58
        private static readonly Color32 ColShellDark = new Color32(0x8E, 0x6A, 0x24, 0xFF);  // #8E6A24
        private static readonly Color32 ColSmokeLight = new Color32(0xC0, 0xCA, 0xD8, 0xFF); // #C0CAD8
        private static readonly Color32 ColSmokeDark = new Color32(0x78, 0x84, 0x96, 0xFF);  // #788496

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct ShootFramePose
        {
            public string Label;
            public float BodyDx;
            public float BodyDy;
            public float TorsoPitchDeg; // (+) forward lean (+X), (-) recoil kickback (-X)
            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;
            public float RightUpperDeg;
            public float RightLowerDeg;
            public float PistolDeg;     // +90 deg = strictly horizontal +X aim
            public bool UseTwoHandGripIK;
            public Vector2 TwoHandCupOffset;
            public float LeftUpperDeg;
            public float LeftLowerDeg;
            public bool ShowMuzzleFlash;
            public int SmokeStage;      // 0 = none, 1 = F4, 2 = F5
            public int ShellStage;      // 0 = none, 1 = F3 eject start, 2 = F4 high arc, 3 = F5 fading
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

        [MenuItem("Crow/Sprites/Bake Enemy Pistol Attack Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            ShootFramePose[] poses = BuildPistolShootPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleShootFrame(diskParts, poses[f], out frameBuffers[f]);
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

            Debug.Log($"[EnemyPistolAttackBaker] Baked 6-frame Pistol Shoot -> {AttackSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static ShootFramePose[] BuildPistolShootPoses()
        {
            // F1~F2: Windup (Draw & Two-Handed Aim Lock-On)
            // F3: Fire! (Muzzle Blast + Initial Recoil + Shell Eject)
            // F4: Peak Recoil Kick & High Shell Arc + Smoke
            // F5: Recovery (Re-aligning barrel + dissipating smoke)
            // F6: Follow-Through lowering smoothly toward Idle
            return new[]
            {
                // F1: Windup 1 - Draw & Raise Pistol (both hands meeting on grip)
                new ShootFramePose
                {
                    Label = "F1",
                    BodyDx = 0.0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 2.0f,
                    FrontThighDeg = 18f,
                    FrontCalfDeg = 2f,
                    BackThighDeg = -20f,
                    BackCalfDeg = -6f,
                    RightUpperDeg = 32f,
                    RightLowerDeg = 68f,
                    PistolDeg = 78f,
                    UseTwoHandGripIK = true,
                    TwoHandCupOffset = new Vector2(-0.3f, -1.2f),
                    ShowMuzzleFlash = false,
                    SmokeStage = 0,
                    ShellStage = 0
                },
                // F2: Windup 2 - Two-Handed Steady Horizontal Aim (+90 deg)
                new ShootFramePose
                {
                    Label = "F2",
                    BodyDx = 0.4f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = 5.0f,
                    FrontThighDeg = 22f,
                    FrontCalfDeg = 0f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -8f,
                    RightUpperDeg = 74f,
                    RightLowerDeg = 88f,
                    PistolDeg = 90f,
                    UseTwoHandGripIK = true,
                    TwoHandCupOffset = new Vector2(-0.4f, -1.2f),
                    ShowMuzzleFlash = false,
                    SmokeStage = 0,
                    ShellStage = 0
                },
                // F3: Active Fire - Muzzle Flash + Immediate Recoil Kick (+102 deg)
                new ShootFramePose
                {
                    Label = "F3",
                    BodyDx = -0.8f,
                    BodyDy = -1.0f,
                    TorsoPitchDeg = -1.5f,
                    FrontThighDeg = 17f,
                    FrontCalfDeg = 2f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -6f,
                    RightUpperDeg = 80f,
                    RightLowerDeg = 98f,
                    PistolDeg = 102f,
                    UseTwoHandGripIK = true,
                    TwoHandCupOffset = new Vector2(-0.4f, -1.2f),
                    ShowMuzzleFlash = true,
                    SmokeStage = 0,
                    ShellStage = 1
                },
                // F4: Peak Recoil & Shell Ejection Arc + Gunsmoke
                new ShootFramePose
                {
                    Label = "F4",
                    BodyDx = -1.0f,
                    BodyDy = -0.5f,
                    TorsoPitchDeg = -3.0f,
                    FrontThighDeg = 16f,
                    FrontCalfDeg = 3f,
                    BackThighDeg = -21f,
                    BackCalfDeg = -6f,
                    RightUpperDeg = 84f,
                    RightLowerDeg = 105f,
                    PistolDeg = 110f,
                    UseTwoHandGripIK = true,
                    TwoHandCupOffset = new Vector2(-0.4f, -1.2f),
                    ShowMuzzleFlash = false,
                    SmokeStage = 1,
                    ShellStage = 2
                },
                // F5: Recoil Recovery - Settling back on target
                new ShootFramePose
                {
                    Label = "F5",
                    BodyDx = -0.3f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 1.5f,
                    FrontThighDeg = 17f,
                    FrontCalfDeg = 2f,
                    BackThighDeg = -21f,
                    BackCalfDeg = -6f,
                    RightUpperDeg = 72f,
                    RightLowerDeg = 86f,
                    PistolDeg = 90f,
                    UseTwoHandGripIK = true,
                    TwoHandCupOffset = new Vector2(-0.4f, -1.2f),
                    ShowMuzzleFlash = false,
                    SmokeStage = 2,
                    ShellStage = 0
                },
                // F6: Follow-Through - Lowering smoothly back to one-handed Idle ready stance
                new ShootFramePose
                {
                    Label = "F6",
                    BodyDx = 0.0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 0.5f,
                    FrontThighDeg = 18f,
                    FrontCalfDeg = 2f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -6f,
                    RightUpperDeg = 20f,
                    RightLowerDeg = 40f,
                    PistolDeg = 48f,
                    UseTwoHandGripIK = false,
                    LeftUpperDeg = 8f,
                    LeftLowerDeg = 18f,
                    ShowMuzzleFlash = false,
                    SmokeStage = 0,
                    ShellStage = 0
                }
            };
        }

        private static string AssembleShootFrame(Texture2D[] parts, ShootFramePose pose, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];

            // Stationary anchor matching Idle stance centered on pelvis (31.0, 26.5)
            float torsoCCWDeg = -pose.TorsoPitchDeg;
            Vector2 pelvisWorld = new Vector2(31.0f, 26.5f + pose.BodyDy);
            Vector2 waistWorld = new Vector2(31.0f + pose.BodyDx, pelvisWorld.y + 0.5f);
            Vector2 torsoPos = waistWorld;

            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulderFwd, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // Compute dominant shooting right hand position first so left support arm can lock onto the grip via 2-bone IK
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);

            float leftUpperDeg = pose.LeftUpperDeg;
            float leftLowerDeg = pose.LeftLowerDeg;
            if (pose.UseTwoHandGripIK)
            {
                SolveElbowDownTwoBoneIK(
                    leftShoulderWorld,
                    rightHandWorld + pose.TwoHandCupOffset,
                    Vector2.Distance(ArmUpLocalShoulder, ArmUpLocalElbow),
                    Vector2.Distance(ArmLoLocalElbow, ArmLoLocalHand),
                    out leftUpperDeg,
                    out leftLowerDeg);
            }

            // 1) Back leg (Left leg)
            Vector2 backHipWorld = pelvisWorld + new Vector2(-1.6f, -2.0f);
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            // 2) Support Left arm (bent lower triangle cupping cleanly directly into pistol grip)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, leftUpperDeg);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, leftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, leftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // 3) Slim Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.35f);

            // 4) Front leg (Right leg)
            Vector2 frontHipWorld = pelvisWorld + new Vector2(1.8f, -2.0f);
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            // 5) Slim Torso
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 6) Head (strictly 0-deg unrotated looking straight down sights)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) Pistol rotated cleanly around grip (F2/F5 at +90 deg = horizontal +X aim, F3/F4 recoil up)
            BlitRotatedPart(parts[7], buf, PistolLocalGrip, rightHandWorld, pose.PistolDeg);

            // 8) Keep support forearm/hand cupping visibly under torso/pistol grip in F1~F5 so both arms read holding gun
            if (pose.UseTwoHandGripIK)
            {
                AlphaCompositeClippedBelowArm(backArmLayer, buf, Mathf.RoundToInt(leftElbowWorld.x) - 1);
            }

            // 9) Front right shooting arm with unbroken #141215 1px outline gripping handle
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            // 9) Muzzle Flash, Gunsmoke & Ejected Brass Casing VFX anchored directly from rotated pistol muzzle/ejection port
            Vector2 muzzleWorld = TransformLocalToWorld(PistolLocalMuzzleTip, PistolLocalGrip, pose.PistolDeg, rightHandWorld);
            Vector2 ejectWorld = TransformLocalToWorld(PistolLocalEjectionPort, PistolLocalGrip, pose.PistolDeg, rightHandWorld);

            if (pose.ShowMuzzleFlash)
            {
                DrawPistolMuzzleFlash(buf, muzzleWorld);
            }
            if (pose.SmokeStage > 0)
            {
                DrawMuzzleSmoke(buf, muzzleWorld, pose.SmokeStage);
            }
            if (pose.ShellStage > 0)
            {
                DrawEjectedBrassCasing(buf, ejectWorld, pose.ShellStage);
            }

            FillInteriorOnePixelHoles(buf);
            GroundCharacterFeetOnlyToY0(buf, out int minX, out int maxX, out int minY, out int maxY, out string muzzleInfo, muzzleWorld);

            outFrame = buf;
            return $"X=[{minX}..{maxX}] Y=[{minY}..{maxY}],W={maxX - minX + 1},H={maxY - minY + 1},Muzzle=({muzzleInfo})";
        }

        private static void DrawPistolMuzzleFlash(Color32[] buf, Vector2 muzzleWorld)
        {
            int mx = Mathf.RoundToInt(muzzleWorld.x) + 1;
            int my = Mathf.RoundToInt(muzzleWorld.y);

            // Sharp 3-tier directional pixel-art handgun muzzle blast (+X forward cone + vertical spark rays)
            // Outer orange blast tips (#FF7B1C)
            Plot(buf, mx + 6, my, ColFlashOrange);
            Plot(buf, mx + 7, my, ColFlashOrange);
            Plot(buf, mx + 5, my + 1, ColFlashOrange);
            Plot(buf, mx + 5, my - 1, ColFlashOrange);
            Plot(buf, mx + 2, my + 3, ColFlashOrange);
            Plot(buf, mx + 2, my - 3, ColFlashOrange);
            Plot(buf, mx + 4, my + 2, ColFlashOrange);
            Plot(buf, mx + 4, my - 2, ColFlashOrange);

            // Bright gold-yellow mid flame (#FFE866)
            Plot(buf, mx + 3, my + 1, ColFlashYellow);
            Plot(buf, mx + 3, my - 1, ColFlashYellow);
            Plot(buf, mx + 4, my, ColFlashYellow);
            Plot(buf, mx + 5, my, ColFlashYellow);
            Plot(buf, mx + 2, my + 2, ColFlashYellow);
            Plot(buf, mx + 2, my - 2, ColFlashYellow);
            Plot(buf, mx + 1, my + 2, ColFlashYellow);
            Plot(buf, mx + 1, my - 2, ColFlashYellow);

            // Pure white hot ignition core (#FFFFFF)
            Plot(buf, mx, my, ColFlashCore);
            Plot(buf, mx + 1, my, ColFlashCore);
            Plot(buf, mx + 2, my, ColFlashCore);
            Plot(buf, mx + 3, my, ColFlashCore);
            Plot(buf, mx + 1, my + 1, ColFlashCore);
            Plot(buf, mx + 1, my - 1, ColFlashCore);
            Plot(buf, mx + 2, my + 1, ColFlashCore);
            Plot(buf, mx + 2, my - 1, ColFlashCore);
        }

        private static void DrawMuzzleSmoke(Color32[] buf, Vector2 muzzleWorld, int stage)
        {
            int mx = Mathf.RoundToInt(muzzleWorld.x) + 1;
            int my = Mathf.RoundToInt(muzzleWorld.y);

            if (stage == 1)
            {
                // F4: Fresh smoke puff curling up-forward
                Plot(buf, mx + 1, my + 1, ColSmokeLight);
                Plot(buf, mx + 2, my + 1, ColSmokeLight);
                Plot(buf, mx + 2, my + 2, ColSmokeDark);
                Plot(buf, mx + 4, my + 2, ColSmokeLight);
                Plot(buf, mx + 5, my + 3, ColSmokeDark);
            }
            else if (stage == 2)
            {
                // F5: Dissipating thin wisp higher forward
                Plot(buf, mx + 2, my + 3, ColSmokeLight);
                Plot(buf, mx + 3, my + 4, ColSmokeDark);
                Plot(buf, mx + 5, my + 4, ColSmokeDark);
            }
        }

        private static void DrawEjectedBrassCasing(Color32[] buf, Vector2 ejectWorld, int stage)
        {
            int ex = Mathf.RoundToInt(ejectWorld.x);
            int ey = Mathf.RoundToInt(ejectWorld.y);

            if (stage == 1)
            {
                // F3: Just clearing slide ejection port (up + slightly back)
                Plot(buf, ex - 1, ey + 3, ColShellBrass);
                Plot(buf, ex - 1, ey + 4, ColShellDark);
            }
            else if (stage == 2)
            {
                // F4: Tumbling horizontal/diagonal peak above shoulder
                Plot(buf, ex - 5, ey + 6, ColShellBrass);
                Plot(buf, ex - 4, ey + 7, ColShellDark);
            }
            else if (stage == 3)
            {
                // F5: Falling clear behind neck/shoulder (zero overlap with cap visor)
                Plot(buf, ex - 16, ey + 4, ColShellDark);
                Plot(buf, ex - 17, ey + 5, ColShellBrass);
            }
        }

        private static void Plot(Color32[] buf, int x, int y, Color32 c)
        {
            if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize) return;
            c.a = 255;
            buf[y * FrameSize + x] = c;
        }

        private static void SolveElbowDownTwoBoneIK(
            Vector2 shoulder,
            Vector2 target,
            float lenUpper,
            float lenLower,
            out float upperDeg,
            out float lowerDeg)
        {
            Vector2 d = target - shoulder;
            float maxReach = Mathf.Max(1.0f, lenUpper + lenLower - 0.1f);
            float minReach = Mathf.Abs(lenUpper - lenLower) + 0.5f;
            float dist = Mathf.Clamp(d.magnitude, minReach, maxReach);

            // BlitRotatedPart angle convention: 0 deg = straight down (-Y), +90 deg = straight right (+X)
            float aimDeg = Mathf.Atan2(d.x, -d.y) * Mathf.Rad2Deg;
            float cosAlpha = Mathf.Clamp((lenUpper * lenUpper + dist * dist - lenLower * lenLower) / (2f * lenUpper * dist), -1f, 1f);
            float alphaDeg = Mathf.Acos(cosAlpha) * Mathf.Rad2Deg;

            // Elbow-down triangle keeps support arm clearly bent beneath shooting arm right to pistol grip
            upperDeg = aimDeg - alphaDeg;
            Vector2 elbow = ComputeJointChild(shoulder, ArmUpLocalShoulder, ArmUpLocalElbow, upperDeg);
            Vector2 fore = target - elbow;
            lowerDeg = Mathf.Atan2(fore.x, -fore.y) * Mathf.Rad2Deg;
        }

        private static void AlphaCompositeClippedBelowArm(Color32[] top, Color32[] bottom, int minX)
        {
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = minX; x < FrameSize; x++)
                {
                    int idx = y * FrameSize + x;
                    if (top[idx].a >= 128)
                    {
                        Color32 c = top[idx];
                        c.a = 255;
                        bottom[idx] = c;
                    }
                }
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
                        break;
                    }
                }
                if (curMinY < FrameSize) break;
            }

            int deltaY = (curMinY < FrameSize && curMinY != 0) ? -curMinY : 0;
            if (deltaY != 0)
            {
                Color32[] shifted = new Color32[FrameSize * FrameSize];
                for (int y = 0; y < FrameSize; y++)
                {
                    int ny = y + deltaY;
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
                    if (buf[y * FrameSize + x].a < 128) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }

            muzzleInfo = $"{Mathf.RoundToInt(muzzleWorld.x)},{Mathf.RoundToInt(muzzleWorld.y + deltaY)}";
        }

        // =====================================================================
        // Importers, Preview & I/O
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
                    name = $"Enemy_Pistol_Attack_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frameBuffers, ShootFramePose[] poses)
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
