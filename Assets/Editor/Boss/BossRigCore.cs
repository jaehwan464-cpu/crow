#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;

namespace Crow.Editor.Boss
{
    /// <summary>
    /// Shared procedural pixel-art parts kit, kinematics pose assembler, outline pass,
    /// synced Body + VisorEye dual-sheet exporter, and preview builder for Boss_SecurityRobot.
    /// Tuned for an imposing, broad-shouldered, old weathered medium-mech (~83px solid body height
    /// = ~2.79u @ 2.15x / 64 PPU, antenna ~2.86u, towering ~1.55x over normal 54px/1.81u enemies).
    /// Canvas: 144x112 @ 64 PPU. All poses face RIGHT (+X) by default.
    /// </summary>
    public static class BossRigCore
    {
        public const int FrameW = 144;
        public const int FrameH = 112;
        public const float PixelsPerUnit = 64f;
        public const int PreviewScale = 2;

        public const string PartsDir = "Assets/Sprites/Boss/Parts";
        public const string SheetsDir = "Assets/Sprites/Boss/Sheets";
        public const string PreviewsDir = "Assets/Sprites/Boss/Previews";

        // Gritty Old-Mech Palette: dark charcoal, oxidized gunmetal, rust patina, soot grime, faded hazard paint
        public static readonly Color32 ColOutline = new Color32(0x0E, 0x0D, 0x11, 0xFF);
        public static readonly Color32 ColGrime = new Color32(0x14, 0x15, 0x19, 0xFF);

        public static readonly Color32 ColArmorDark = new Color32(0x1A, 0x1D, 0x23, 0xFF);
        public static readonly Color32 ColArmorBase = new Color32(0x2A, 0x2F, 0x37, 0xFF);
        public static readonly Color32 ColArmorHi = new Color32(0x3D, 0x44, 0x4F, 0xFF);
        public static readonly Color32 ColArmorSpec = new Color32(0x58, 0x61, 0x6F, 0xFF);

        public static readonly Color32 ColBackDark = new Color32(0x12, 0x14, 0x19, 0xFF);
        public static readonly Color32 ColBackBase = new Color32(0x1E, 0x22, 0x29, 0xFF);
        public static readonly Color32 ColBackHi = new Color32(0x2E, 0x34, 0x3E, 0xFF);

        public static readonly Color32 ColJointDark = new Color32(0x12, 0x14, 0x18, 0xFF);
        public static readonly Color32 ColJointMid = new Color32(0x22, 0x26, 0x2D, 0xFF);
        public static readonly Color32 ColJointHi = new Color32(0x37, 0x3E, 0x48, 0xFF);

        public static readonly Color32 ColRustDark = new Color32(0x38, 0x20, 0x15, 0xFF);
        public static readonly Color32 ColRustBase = new Color32(0x56, 0x31, 0x1E, 0xFF);
        public static readonly Color32 ColRustHi = new Color32(0x73, 0x43, 0x28, 0xFF);

        public static readonly Color32 ColHazardDark = new Color32(0x52, 0x2A, 0x10, 0xFF);
        public static readonly Color32 ColHazardBase = new Color32(0x8E, 0x4B, 0x19, 0xFF);
        public static readonly Color32 ColHazardHi = new Color32(0xAE, 0x61, 0x24, 0xFF);

        public static readonly Color32 ColVisorHousing = new Color32(0x0D, 0x0E, 0x12, 0xFF);
        public static readonly Color32 ColEyePreviewCore = new Color32(0xFF, 0x8A, 0x2B, 0xFF);
        public static readonly Color32 ColEyePreviewRim = new Color32(0xC9, 0x32, 0x10, 0xFF);
        public static readonly Color32 ColEyeRuntimeCore = new Color32(0xFF, 0xFF, 0xFF, 0xFF);
        public static readonly Color32 ColEyeRuntimeRim = new Color32(0xBE, 0xBE, 0xBE, 0xFF);

        public static readonly Color32 ColBatonGrip = new Color32(0x18, 0x1A, 0x20, 0xFF);
        public static readonly Color32 ColBatonShaft = new Color32(0x3E, 0x46, 0x52, 0xFF);
        public static readonly Color32 ColBatonTip = new Color32(0x61, 0x6D, 0x7D, 0xFF);

        public static readonly Color32 ColShieldDark = new Color32(0x1B, 0x1F, 0x25, 0xFF);
        public static readonly Color32 ColShieldBase = new Color32(0x2D, 0x33, 0x3D, 0xFF);
        public static readonly Color32 ColShieldHi = new Color32(0x43, 0x4C, 0x59, 0xFF);
        public static readonly Color32 ColShieldRim = new Color32(0x5E, 0x69, 0x78, 0xFF);
        public static readonly Color32 ColShieldGlass = new Color32(0x13, 0x1A, 0x22, 0xFF);
        public static readonly Color32 ColShieldGlint = new Color32(0x46, 0x5D, 0x70, 0xFF);

        // SMG blackened housing + steel-blue rail/barrel highlights so dual guns pop against dark armor
        public static readonly Color32 ColGunDark = new Color32(0x16, 0x1A, 0x22, 0xFF);
        public static readonly Color32 ColGunBase = new Color32(0x32, 0x3C, 0x4B, 0xFF);
        public static readonly Color32 ColGunMetal = new Color32(0x52, 0x61, 0x76, 0xFF);
        public static readonly Color32 ColGunHi = new Color32(0x7C, 0x8E, 0xA8, 0xFF);

        public enum ArmMode
        {
            RetractedClaw,
            BuiltInSmgDeployed,
            DetachedGone
        }

        public enum ShieldMode
        {
            OpenOnFrontArm,
            HingeFoldStage1,
            HingeFoldStage2,
            FoldedOnFrontArm,
            BrokenGone
        }

        public enum BatonMode
        {
            HeldInBackHand,
            HolsteredOnHip,
            GoneOrThrown
        }

        public enum MeleeVfxMode
        {
            None = 0,
            ShieldBashWave = 1,
            ChargeSpeedStreak = 2,
            FloorSlamGoldSpark = 3,
            BatonCleaveCyan = 4,
            SlashSweepOrange = 5,
            SlashUppercutAmber = 6,
            GroundShockwaveTwin = 7,
            ShoulderRamShock = 8
        }

        public enum RangedVfxMode
        {
            None = 0,
            LaserSightRed = 1,
            BoosterMisfireSparks = 2,
            BarrelOverheatGlow = 3,
            BarrelSteamCool = 4
        }

        public enum StatusVfxMode
        {
            None = 0,
            ShieldShatterBlue = 1,
            BerserkCrimsonSpark = 2,
            ArmBlowoutSparks = 3,
            CoreDeathExplosion = 4,
            WreckSmoke = 5,
            DetachedArmsFalling = 6
        }

        public struct PartSprite
        {
            public int W;
            public int H;
            public Vector2 Pivot;
            public Color32[] Pixels;
        }

        public sealed class BossPartsKit
        {
            public PartSprite Head;
            public PartSprite HeadEyeMask;
            public PartSprite Torso;
            public PartSprite Pelvis;

            public PartSprite ArmRightUpper;
            public PartSprite ArmLeftUpper;
            public PartSprite ForearmRightRetracted;
            public PartSprite ForearmLeftRetracted;
            public PartSprite ForearmRightSmg;
            public PartSprite ForearmLeftSmg;

            public PartSprite Baton;
            public PartSprite BatonHolstered;
            public PartSprite ShieldOpen;
            public PartSprite ShieldHinge1;
            public PartSprite ShieldHinge2;
            public PartSprite ShieldFolded;

            public PartSprite ThighFront;
            public PartSprite CalfFront;
            public PartSprite ThighBack;
            public PartSprite CalfBack;
        }

        public struct BossFramePose
        {
            public string Label;

            public float BodyDx;
            public float BodyDy;
            public float PelvisAngleDeg;
            public float TorsoAngleDeg;
            public float HeadAngleDeg;

            public float BackUpperArmDeg;
            public float BackForearmBendDeg;

            public float FrontUpperArmDeg;
            public float FrontForearmBendDeg;

            public float FrontThighDeg;
            public float FrontKneeBendDeg;
            public float FrontHipLiftDy;

            public float BackThighDeg;
            public float BackKneeBendDeg;
            public float BackHipLiftDy;

            public ArmMode FrontArmMode;
            public ArmMode BackArmMode;
            public ShieldMode ShieldMode;
            public BatonMode BatonMode;

            public Vector2 ShieldOffset;
            public float ShieldAngleDeg;
            public float BatonRelativeAngleDeg;
            public Vector2 BatonHandOffset;

            public bool HideEye;
            public bool DimEye;

            public bool FrontMuzzleFlash;
            public bool BackMuzzleFlash;
            public float MuzzleFlashSize;
            public bool BoosterFlame;
            public float BoosterStrength;
            public MeleeVfxMode MeleeVfx;
            public Vector2 MeleeVfxOffset;
            public float MeleeVfxScale;
            public RangedVfxMode RangedVfx;
            public Vector2 RangedVfxOffset;
            public float RangedVfxScale;
            public StatusVfxMode StatusVfx;
            public Vector2 StatusVfxOffset;
            public float StatusVfxScale;
            public bool ExplodedShatterBody;
            public float ShatterProgress;
            public bool SnapLowestToZero;

            public static BossFramePose CreateDefaultMelee(string label = "Melee")
            {
                return new BossFramePose
                {
                    Label = label,
                    FrontArmMode = ArmMode.RetractedClaw,
                    BackArmMode = ArmMode.RetractedClaw,
                    ShieldMode = ShieldMode.OpenOnFrontArm,
                    BatonMode = BatonMode.HeldInBackHand,
                    // Shield arm tucked tight at ribs so heavy breach wall braces flush against chest!
                    BackUpperArmDeg = 8f,
                    BackForearmBendDeg = 76f,
                    FrontUpperArmDeg = -22f,
                    FrontForearmBendDeg = 32f,
                    FrontThighDeg = 14f,
                    FrontKneeBendDeg = -22f,
                    BackThighDeg = -16f,
                    BackKneeBendDeg = -18f,
                    ShieldOffset = new Vector2(0f, -2f),
                    ShieldAngleDeg = -2f,
                    BatonRelativeAngleDeg = -124f,
                    MuzzleFlashSize = 1f,
                    BoosterStrength = 1f,
                    SnapLowestToZero = true
                };
            }

            public static BossFramePose CreateDefaultRanged(string label = "Ranged")
            {
                return new BossFramePose
                {
                    Label = label,
                    FrontArmMode = ArmMode.BuiltInSmgDeployed,
                    BackArmMode = ArmMode.BuiltInSmgDeployed,
                    ShieldMode = ShieldMode.FoldedOnFrontArm,
                    BatonMode = BatonMode.HolsteredOnHip,
                    BackUpperArmDeg = 40f,
                    BackForearmBendDeg = 60f,
                    FrontUpperArmDeg = 26f,
                    FrontForearmBendDeg = 68f,
                    FrontThighDeg = 14f,
                    FrontKneeBendDeg = -22f,
                    BackThighDeg = -16f,
                    BackKneeBendDeg = -18f,
                    ShieldOffset = new Vector2(-1f, 0f),
                    ShieldAngleDeg = 0f,
                    MuzzleFlashSize = 1f,
                    BoosterStrength = 1f,
                    SnapLowestToZero = true
                };
            }
        }

        // =========================================================================
        // 1. TOWERING MEDIUM-MECH PARTS KIT (Body mass up to ~83px / 2.79u!)
        // =========================================================================
        public static BossPartsKit BuildPartsKit()
        {
            return new BossPartsKit
            {
                Head = BuildHeadPart(false),
                HeadEyeMask = BuildHeadPart(true),
                Torso = BuildTorsoPart(),
                Pelvis = BuildPelvisPart(),
                ArmRightUpper = BuildUpperArmPart(false),
                ArmLeftUpper = BuildUpperArmPart(true),
                ForearmRightRetracted = BuildRetractedForearmPart(false),
                ForearmLeftRetracted = BuildRetractedForearmPart(true),
                ForearmRightSmg = BuildSmgForearmPart(false),
                ForearmLeftSmg = BuildSmgForearmPart(true),
                Baton = BuildBatonPart(false),
                BatonHolstered = BuildBatonPart(true),
                ShieldOpen = BuildOpenShieldPart(),
                ShieldHinge1 = BuildShieldHingeStage1Part(),
                ShieldHinge2 = BuildShieldHingeStage2Part(),
                ShieldFolded = BuildFoldedShieldPart(),
                ThighFront = BuildThighPart(false),
                CalfFront = BuildCalfPart(false),
                ThighBack = BuildThighPart(true),
                CalfBack = BuildCalfPart(true)
            };
        }

        private static PartSprite NewPart(int w, int h, float pivotX, float pivotY)
        {
            return new PartSprite
            {
                W = w,
                H = h,
                Pivot = new Vector2(pivotX, pivotY),
                Pixels = new Color32[w * h]
            };
        }

        private static PartSprite BuildHeadPart(bool eyeMaskOnly)
        {
            // More compact, deep-set armored CRT head (28x24, neck pivot 13.5, 4.5)
            // Smaller head-to-chest ratio instantly sells massive hulking Medium-Mech bulk!
            var p = NewPart(28, 24, 13.5f, 4.5f);

            if (!eyeMaskOnly)
            {
                // Short thick comm antenna stub
                DrawThickLine(p, 8, 16, 6, 21, 1, ColOutline);
                SetPx(p, 7, 19, ColRustBase);
                FillRect(p, 7, 15, 10, 17, ColJointMid);

                // Compact boxy sensor head (X=6..23, Y=4..16 -> 18x13!)
                FillBevelBox(p, 6, 4, 23, 16, ColArmorDark, ColArmorBase, ColArmorHi);
                FillRect(p, 8, 14, 22, 16, ColArmorHi);
                SetPx(p, 12, 16, ColArmorSpec);
                SetPx(p, 16, 15, ColArmorDark);
                SetPx(p, 17, 14, ColRustBase);
                SetPx(p, 9, 13, ColRustDark);

                // Jaw & intake vents
                FillRect(p, 8, 4, 22, 6, ColArmorDark);
                for (int vx = 9; vx <= 15; vx += 2) SetPx(p, vx, 5, ColGrime);

                // Cheek armor bolt
                FillRect(p, 8, 8, 12, 12, ColArmorDark);
                FillRect(p, 9, 9, 11, 11, ColJointHi);

                // Menacing glaring visor slit under overhanging armor brow (X=14..23, Y=7..14)
                FillRect(p, 14, 7, 23, 14, ColVisorHousing);
                FillRect(p, 14, 12, 23, 15, ColArmorDark);
                DrawHLine(p, 15, 22, 14, ColArmorHi);
                SetPx(p, 23, 11, ColArmorDark);

                ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            }
            else
            {
                // Sharp glaring sensor eye (X=16..21, Y=8..11)
                FillRect(p, 16, 8, 21, 11, ColEyeRuntimeRim);
                FillRect(p, 17, 9, 20, 11, ColEyeRuntimeCore);
            }
            return p;
        }

        private static PartSprite BuildTorsoPart()
        {
            // MASSIVE BROAD JUGGERNAUT TORSO (62x46, waist pivot 29.5, 5.5)
            // Huge front-to-back armored bulk (X=4..50 = 47px deep including reactor backpack!)
            var p = NewPart(62, 46, 29.5f, 5.5f);

            // Massive Dorsal Reactor & Twin Heavy Thruster Stacks (X=3..17, Y=10..33)
            FillBevelBox(p, 3, 12, 17, 33, ColJointDark, ColArmorDark, ColArmorBase);
            FillBevelBox(p, 4, 15, 14, 30, ColJointDark, ColJointMid, ColArmorHi);
            FillRect(p, 4, 9, 12, 13, ColGrime); // heavy exhaust vent mouths
            FillRect(p, 7, 32, 14, 35, ColArmorDark); // upper exhaust stack cap
            SetPx(p, 8, 24, ColRustBase);
            SetPx(p, 9, 23, ColRustDark);
            SetPx(p, 6, 17, ColHazardBase);

            // Thick Hydraulic Core Waist (NO skinny waist! X=15..41, Y=5..16 = 27px thick!)
            FillBevelBox(p, 15, 5, 41, 16, ColJointDark, ColJointMid, ColArmorDark);
            for (int ry = 7; ry <= 14; ry += 2) DrawHLine(p, 16, 40, ry, ColOutline);
            // Vertical hydraulic shock cylinders flanking abdomen
            FillRect(p, 18, 6, 20, 14, ColJointHi);
            FillRect(p, 35, 6, 37, 14, ColJointHi);
            SetPx(p, 24, 9, ColRustDark);
            SetPx(p, 31, 11, ColRustBase);

            // Towering Broad Armored Hunch Shroud / Collar Cowling (X=10..35, Y=29..41)
            FillBevelBox(p, 10, 29, 35, 41, ColArmorDark, ColArmorBase, ColArmorHi);
            FillRect(p, 12, 38, 31, 41, ColArmorHi);
            SetPx(p, 16, 41, ColArmorSpec);
            SetPx(p, 17, 41, ColArmorSpec);
            SetPx(p, 20, 36, ColRustBase);
            SetPx(p, 21, 35, ColRustDark);
            DrawVLine(p, 15, 31, 37, ColGrime);

            // Huge Deep Barrel Chest Armor Block (X=12..49, Y=14..34 -> 38px chest depth!)
            FillBevelBox(p, 12, 14, 49, 34, ColArmorDark, ColArmorBase, ColArmorHi);
            // Sloped Heavy Forward Prow Breastplate Slab (X=25..50, Y=16..32)
            FillBevelBox(p, 25, 16, 50, 32, ColArmorDark, ColArmorBase, ColArmorHi);
            DrawVLine(p, 50, 17, 31, ColArmorSpec);
            DrawHLine(p, 26, 49, 32, ColArmorSpec);
            DrawHLine(p, 26, 49, 16, ColGrime);

            // Bold Scratched Diagonal Caution Stripes on Massive Prow Chest (X=29..47, Y=18..27)
            for (int y = 18; y <= 27; y++)
            {
                for (int x = 29; x <= 47; x++)
                {
                    int diag = (x + y) % 5;
                    SetPx(p, x, y, diag < 2 ? (y >= 24 ? ColHazardHi : ColHazardBase) : ColJointDark);
                }
            }
            // Battle gouges & rust corrosion
            SetPx(p, 32, 23, ColArmorSpec); SetPx(p, 33, 24, ColArmorDark); SetPx(p, 34, 25, ColArmorSpec);
            SetPx(p, 40, 20, ColRustBase); SetPx(p, 41, 21, ColRustDark);
            SetPx(p, 30, 26, ColArmorBase); SetPx(p, 31, 25, ColArmorBase);
            FillRect(p, 14, 17, 19, 20, ColRustDark);
            SetPx(p, 16, 19, ColRustBase);
            SetPx(p, 21, 28, ColRustDark);
            SetPx(p, 45, 29, ColArmorDark);

            // Giant Bolted Shoulder Mount Drum
            FillRect(p, 16, 22, 26, 31, ColJointMid);
            DrawHLine(p, 17, 25, 31, ColArmorHi);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildPelvisPart()
        {
            // Wide Heavy Armored Pelvis + Side Hip Armor Skirts (44x22, belt pivot 21.5, 13.5)
            var p = NewPart(44, 22, 21.5f, 13.5f);
            FillBevelBox(p, 7, 10, 36, 16, ColJointDark, ColArmorDark, ColArmorBase);
            // Side armored hip skirts hanging over upper thighs
            FillBevelBox(p, 6, 4, 13, 13, ColArmorDark, ColArmorBase, ColArmorHi);
            FillBevelBox(p, 30, 4, 37, 13, ColArmorDark, ColArmorBase, ColArmorHi);
            // Heavy armored center groin block
            FillBevelBox(p, 14, 2, 29, 11, ColArmorDark, ColArmorBase, ColArmorHi);
            FillRect(p, 17, 3, 26, 8, ColGrime);
            SetPx(p, 9, 8, ColRustBase);
            SetPx(p, 33, 7, ColRustDark);
            SetPx(p, 21, 9, ColArmorSpec);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildUpperArmPart(bool backArm)
        {
            // Giant Hulking Juggernaut Shoulder Pauldron + Thick Piston Arm (34x32, shoulder pivot 16.5, 22.5 -> elbow 16.5, 7.5 = 15px)
            var p = NewPart(34, 32, 16.5f, 22.5f);
            Color32 cDk = backArm ? ColBackDark : ColArmorDark;
            Color32 cMd = backArm ? ColBackBase : ColArmorBase;
            Color32 cHi = backArm ? ColBackHi : ColArmorHi;

            // Thick piston upper arm (11px wide!)
            FillBevelBox(p, 11, 5, 21, 21, ColJointDark, cDk, cMd);
            DrawVLine(p, 17, 7, 18, ColJointHi);

            // Oversized Layered Shoulder Shield Pauldron (22px wide!)
            FillBevelBox(p, 5, 16, 27, 27, cDk, cMd, cHi);
            FillRect(p, 7, 25, 24, 29, cHi);
            if (!backArm)
            {
                DrawHLine(p, 8, 23, 29, ColArmorSpec);
                FillRect(p, 7, 18, 15, 21, ColHazardBase);
                SetPx(p, 11, 19, ColArmorDark);
                SetPx(p, 19, 24, ColRustBase);
                SetPx(p, 20, 23, ColRustDark);
                SetPx(p, 23, 18, ColRustDark);
                SetPx(p, 8, 26, ColArmorSpec);
            }
            FillRect(p, 11, 5, 21, 9, ColJointMid);
            SetPx(p, 16, 7, ColArmorHi);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildRetractedForearmPart(bool backArm)
        {
            // Thick Crush Gauntlets (26x27, elbow 12.5, 22.5 -> hand 12.5, 7.0 = 15.5px)
            var p = NewPart(26, 27, 12.5f, 22.5f);
            Color32 cDk = backArm ? ColBackDark : ColArmorDark;
            Color32 cMd = backArm ? ColBackBase : ColArmorBase;
            Color32 cHi = backArm ? ColBackHi : ColArmorHi;

            FillBevelBox(p, 6, 8, 18, 23, cDk, cMd, cHi);
            DrawVLine(p, 15, 10, 19, ColGrime);
            FillRect(p, 7, 14, 14, 16, backArm ? ColHazardDark : ColHazardBase);
            if (!backArm)
            {
                SetPx(p, 10, 19, ColRustDark);
                SetPx(p, 9, 10, ColRustBase);
                SetPx(p, 16, 21, ColArmorSpec);
            }
            FillRect(p, 7, 5, 17, 8, ColJointMid);
            FillRect(p, 7, 2, 11, 5, cMd);
            FillRect(p, 14, 2, 18, 5, cDk);
            SetPx(p, 9, 1, ColOutline);
            SetPx(p, 16, 1, ColOutline);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildSmgForearmPart(bool backArm)
        {
            // Sleek Gauntlet + Crisp Built-In SMG (28x42, elbow pivot 11.5, 36.5)
            // When Forearm bends ~80-90 deg forward (+X), local +X becomes UP and local -Y becomes FORWARD (+X)!
            // So:
            //   - Higher local X = TOP rail of SMG (bright steel-blue specular ridge!)
            //   - Lower local X = UNDERSIDE of SMG (protruding vertical magazine!)
            //   - Lower local Y (Y=1..14) = Long stepped barrel + perforated suppressor jutting clearly past cuff!
            var p = NewPart(28, 42, 11.5f, 36.5f);
            Color32 cDk = backArm ? ColBackDark : ColArmorDark;
            Color32 cMd = backArm ? ColBackBase : ColArmorBase;
            Color32 cHi = backArm ? ColBackHi : ColArmorHi;
            Color32 gDk = ColGunDark;
            Color32 gMd = backArm ? ColGunDark : ColGunBase;
            Color32 gMt = backArm ? ColGunBase : ColGunMetal;
            Color32 gHi = backArm ? ColGunMetal : ColGunHi;

            // Armored elbow & forearm cuff (X=7..15, Y=24..37)
            FillBevelBox(p, 7, 24, 15, 37, cDk, cMd, cHi);
            FillRect(p, 8, 28, 14, 30, backArm ? ColHazardDark : ColHazardBase);
            if (!backArm) SetPx(p, 9, 33, ColRustBase);

            // Integrated SMG Upper Receiver & Rail Pod (X=8..19, Y=14..26) — clearly distinct lighter steel-blue!
            FillBevelBox(p, 8, 14, 18, 26, gDk, gMd, gMt);
            // Bright stepped top receiver rail + rear iron sight (local X=17..19)
            DrawVLine(p, 18, 15, 25, gHi);
            DrawVLine(p, 19, 17, 24, gHi);
            SetPx(p, 19, 25, gMt); // rear sight post
            SetPx(p, 19, 16, gHi); // front sight post
            // Cooling/ejection port recesses
            FillRect(p, 15, 17, 16, 22, ColGrime);
            SetPx(p, 14, 19, gMt);

            // Unmistakable Protruding Vertical Magazine + Drum Latch sticking OUT the underside (local X=2..8, Y=16..20)
            FillBevelBox(p, 2, 16, 8, 20, ColJointDark, gMd, gMt);
            DrawHLine(p, 2, 7, 20, gHi);
            SetPx(p, 3, 17, ColRustDark);

            // Long Crisp Stepped Barrel + Suppressor Sleeve protruding way forward (local X=12..16, Y=2..14)
            // Narrower 5px barrel cleanly separated from thick cuff so it reads 100% as a GUN barrel!
            FillRect(p, 13, 11, 16, 14, gMt); // barrel collar
            FillBevelBox(p, 12, 3, 16, 11, gDk, gMd, gMt); // suppressor cylinder
            DrawVLine(p, 16, 4, 10, gHi); // top bright cylindrical highlight along suppressor!
            DrawVLine(p, 12, 3, 11, ColOutline);
            // Perforated suppressor slots & muzzle brake tip (Y=1..3)
            SetPx(p, 14, 6, ColGrime);
            SetPx(p, 14, 8, ColGrime);
            FillRect(p, 13, 1, 15, 3, gDk);
            SetPx(p, 15, 2, gMt); // muzzle rim catchlight

            // Mechanical hand grip clutching beneath receiver housing
            FillRect(p, 6, 20, 9, 24, cDk);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildBatonPart(bool holstered)
        {
            if (holstered)
            {
                var p = NewPart(10, 25, 4.5f, 20.5f);
                FillRect(p, 4, 17, 5, 21, ColBatonGrip);
                FillRect(p, 3, 16, 6, 17, ColJointMid);
                FillRect(p, 4, 2, 5, 16, ColBatonShaft);
                SetPx(p, 4, 4, ColHazardBase);
                SetPx(p, 5, 4, ColHazardBase);
                ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
                return p;
            }
            else
            {
                // Massive Industrial Shock Crush-Baton (14x38, grip pivot 6.5, 6.5)
                var p = NewPart(14, 38, 6.5f, 6.5f);
                FillRect(p, 6, 2, 7, 9, ColBatonGrip);
                FillRect(p, 3, 9, 10, 11, ColArmorHi);
                FillRect(p, 5, 11, 8, 13, ColHazardBase);
                FillBevelBox(p, 5, 13, 8, 34, ColArmorDark, ColBatonShaft, ColBatonTip);
                SetPx(p, 5, 22, ColRustDark);
                SetPx(p, 7, 25, ColArmorDark);
                DrawHLine(p, 5, 8, 30, ColArmorSpec);
                DrawHLine(p, 5, 8, 33, ColHazardHi);

                ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
                return p;
            }
        }

        private static PartSprite BuildOpenShieldPart()
        {
            // Heavy 3/4 Side-Angled +X-Facing Steel Breach Wall (22x62 -> ~15px wide x 57px tall!)
            // Just like Enemy_Shield's 3/4 side-angle: thick 4px dark inner depth return flange on left (X=3..6)
            // + foreshortened 9px +X-facing outer steel wall on right (X=7..16) so it clearly guards RIGHT (+X), NOT camera!
            var p = NewPart(22, 62, 6.5f, 35.5f);

            // 1. Thick dark inner side thickness / handle return flange facing back-left (X=3..6, Y=2..57)
            FillRect(p, 3, 2, 6, 57, ColGrime);
            DrawVLine(p, 4, 3, 56, ColShieldDark);
            DrawVLine(p, 5, 4, 55, ColArmorDark);
            FillRect(p, 4, 28, 6, 36, ColOutline); // dark handle recess grip inside flange
            DrawVLine(p, 6, 3, 56, ColOutline);    // hard corner crease dividing side edge & +X armor face!

            // 2. Foreshortened +X-facing outer heavy armor plate (X=7..16, Y=2..57 -> 10px angled face)
            FillBevelBox(p, 7, 2, 16, 57, ColShieldDark, ColShieldBase, ColShieldHi);
            DrawVLine(p, 16, 3, 56, ColShieldRim); // bright steel leading edge facing +X attack direction!
            DrawVLine(p, 15, 4, 55, ColShieldHi);
            DrawHLine(p, 7, 16, 57, ColShieldRim);
            DrawHLine(p, 7, 15, 2, ColArmorDark);

            // Foreshortened horizontal armored glass viewport slit near head level (X=9..14, Y=43..49)
            FillRect(p, 8, 42, 15, 50, ColJointDark);
            FillRect(p, 9, 43, 14, 48, ColShieldGlass);
            DrawHLine(p, 10, 13, 46, ColShieldGlint);

            // Bold foreshortened caution hazard band across middle wall (X=8..15, Y=23..32)
            for (int y = 23; y <= 32; y++)
            {
                for (int x = 8; x <= 15; x++)
                {
                    int d = (x + y) % 4;
                    SetPx(p, x, y, d < 2 ? (y >= 29 ? ColHazardHi : ColHazardBase) : ColGrime);
                }
            }

            // Battle scratches, rivets & deep rust patina
            DrawHLine(p, 10, 15, 37, ColShieldRim);
            DrawHLine(p, 11, 14, 36, ColGrime);
            SetPx(p, 10, 27, ColShieldRim); SetPx(p, 11, 26, ColGrime);
            FillRect(p, 8, 4, 12, 8, ColRustDark); SetPx(p, 11, 7, ColRustBase); SetPx(p, 9, 9, ColRustHi);
            FillRect(p, 12, 51, 15, 55, ColRustDark); SetPx(p, 13, 52, ColRustBase);
            SetPx(p, 12, 16, ColRustBase); SetPx(p, 13, 15, ColRustDark);
            // Rivets along edge crease X=8
            for (int ry = 12; ry <= 52; ry += 10) SetPx(p, 8, ry, ColShieldRim);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildShieldHingeStage1Part()
        {
            // True 3/4 +X Profile Hinge Stage 1 (~30 deg off-vertical -> 47px tall!):
            // Same coordinate convention as OpenShield: LEFT (X=3..6) inner flange, RIGHT (X=7..16) +X armor face.
            // Top visor leaf & bottom foot leaf are ~75% unfolded with clear steel hinge joints!
            var p = NewPart(26, 54, 6.5f, 30.5f);

            // Center 3/4 core slab (X=3..16, Y=18..36 -> 19px tall)
            FillRect(p, 3, 18, 6, 36, ColGrime);
            DrawVLine(p, 5, 18, 36, ColShieldDark);
            FillBevelBox(p, 7, 18, 16, 36, ColShieldDark, ColShieldBase, ColShieldHi);
            DrawVLine(p, 16, 18, 36, ColShieldRim);
            for (int y = 21; y <= 31; y++)
            {
                for (int x = 8; x <= 15; x++)
                {
                    int d = (x + y) % 4;
                    SetPx(p, x, y, d < 2 ? (y >= 27 ? ColHazardHi : ColHazardBase) : ColGrime);
                }
            }

            // Heavy steel hinges protruding on upper & lower seams
            FillRect(p, 13, 35, 17, 38, ColJointHi);
            FillRect(p, 13, 16, 17, 19, ColJointHi);

            // Upper glass visor leaf unfolding upward-forward (+Y, +X tilt) -> reaches Y=49!
            for (int step = 0; step <= 11; step++)
            {
                int wx = 12 + (step * 4) / 11; // sweeps slightly back-to-front or forward hinge (~25 deg open)
                int wy = 37 + step;
                FillRect(p, wx - 4, wy, wx + 2, wy + 1, step >= 5 && step <= 9 ? ColShieldGlass : ColShieldHi);
                SetPx(p, wx + 2, wy, ColShieldRim);
                SetPx(p, wx - 5, wy, ColGrime);
            }
            DrawHLine(p, 11, 18, 49, ColShieldRim);

            // Lower armor foot unfolding downward-forward (-Y, +X tilt) -> reaches Y=5!
            for (int step = 0; step <= 12; step++)
            {
                int wx = 12 + (step * 4) / 12;
                int wy = 17 - step;
                FillRect(p, wx - 4, wy, wx + 2, wy + 1, ColShieldBase);
                SetPx(p, wx + 2, wy, ColShieldRim);
                SetPx(p, wx - 5, wy, ColGrime);
                if (step >= 7 && step <= 9) SetPx(p, wx - 2, wy, ColRustDark);
            }
            DrawHLine(p, 11, 18, 5, ColArmorDark);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildShieldHingeStage2Part()
        {
            // True 3/4 +X Profile Hinge Stage 2 (just cracked open from clamped fold -> 34px tall!):
            // Consistent LEFT=inner bracket, RIGHT=+X outer folded leaves spreading outward-up & outward-down!
            var p = NewPart(26, 40, 7.5f, 19.5f);

            // Inner flange + core slab (X=4..12, Y=11..28)
            FillRect(p, 4, 12, 6, 27, ColGrime);
            FillBevelBox(p, 7, 11, 12, 28, ColShieldDark, ColShieldBase, ColShieldHi);

            // Upper folded leaf pivoting UP-FORWARD from top hinge (Y=20..33)
            for (int step = 0; step <= 8; step++)
            {
                int wx = 13 + step / 2;
                int wy = 22 + step;
                FillRect(p, wx - 1, wy, wx + 3, wy + 2, step >= 4 && step <= 6 ? ColShieldGlass : ColShieldHi);
                SetPx(p, wx + 3, wy + 1, ColShieldRim);
            }
            // Lower folded leaf pivoting DOWN-FORWARD from bottom hinge (Y=6..19)
            for (int step = 0; step <= 8; step++)
            {
                int wx = 13 + step / 2;
                int wy = 17 - step;
                FillRect(p, wx - 1, wy - 2, wx + 3, wy, ColShieldBase);
                SetPx(p, wx + 3, wy - 1, ColShieldRim);
            }

            // Hazard accent & exposed Hinge Pin Knuckles
            FillRect(p, 9, 17, 11, 22, ColHazardBase);
            FillRect(p, 10, 26, 14, 29, ColJointHi);
            FillRect(p, 10, 10, 14, 13, ColJointHi);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildFoldedShieldPart()
        {
            // Clamped Shut 3-Layer Stacked Shield (08B_FOLD -> 22px compact slab):
            // UNIFIED orientation with Open/Hinge1/Hinge2: LEFT (X=3..5) inner bracket, RIGHT (X=6..12) +X outer carapace!
            // Drawn on horizontal forearm at (frontForearmWorldDeg - 180 deg) so RIGHT (+X) faces straight DOWN/OUTSIDE (-Y)!
            var p = NewPart(18, 28, 5.5f, 13.5f);

            // Inner attachment bracket touching the forearm (X=3..5)
            FillRect(p, 3, 4, 5, 23, ColGrime);
            // Center core slab edge (X=6..8)
            FillBevelBox(p, 6, 3, 8, 24, ColShieldDark, ColShieldBase, ColShieldHi);
            DrawVLine(p, 8, 3, 24, ColOutline); // stacked layer seam!
            // Clamped outer folded top/bottom carapace wings facing outward +X (X=9..13)
            FillBevelBox(p, 9, 3, 13, 13, ColShieldDark, ColShieldBase, ColShieldHi);
            FillBevelBox(p, 9, 14, 13, 24, ColShieldDark, ColShieldHi, ColShieldRim);
            DrawVLine(p, 13, 4, 23, ColShieldRim); // bright outer steel ridge facing outward!
            DrawHLine(p, 9, 13, 13, ColOutline);  // center seam where folded top/bottom wings clamp shut!
            // High-contrast caution stripe & hinge lock latches along outer carapace
            for (int y = 16; y <= 21; y++)
            {
                bool haz = ((y + 1) % 3) != 0;
                SetPx(p, 10, y, haz ? ColHazardBase : ColOutline);
                SetPx(p, 11, y, haz ? ColHazardHi : ColOutline);
            }
            FillRect(p, 8, 5, 11, 7, ColJointHi);
            FillRect(p, 8, 21, 11, 23, ColJointHi);
            SetPx(p, 12, 10, ColRustBase);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildThighPart(bool backLeg)
        {
            // Ultra-thick hydraulic quad armor (24x25, hip pivot 11.5, 20.5 -> knee 11.5, 3.0 = 17.5px)
            var p = NewPart(24, 25, 11.5f, 20.5f);
            Color32 cDk = backLeg ? ColBackDark : ColArmorDark;
            Color32 cMd = backLeg ? ColBackBase : ColArmorBase;
            Color32 cHi = backLeg ? ColBackHi : ColArmorHi;

            FillRect(p, 8, 18, 15, 22, ColJointMid);
            FillBevelBox(p, 3, 4, 19, 20, cDk, cMd, cHi);
            if (!backLeg)
            {
                DrawVLine(p, 18, 6, 18, ColArmorSpec);
                FillRect(p, 6, 8, 13, 15, cDk);
                SetPx(p, 10, 11, ColRustDark);
                SetPx(p, 9, 12, ColRustBase);
            }
            FillRect(p, 7, 2, 15, 5, ColJointMid);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        private static PartSprite BuildCalfPart(bool backLeg)
        {
            // Massive broad industrial greave + clawed mech foot (28x27, knee pivot 11.5, 22.5 -> sole Y=2 -> 20.5px!)
            var p = NewPart(28, 27, 11.5f, 22.5f);
            Color32 cDk = backLeg ? ColBackDark : ColArmorDark;
            Color32 cMd = backLeg ? ColBackBase : ColArmorBase;
            Color32 cHi = backLeg ? ColBackHi : ColArmorHi;

            FillBevelBox(p, 6, 18, 19, 25, cDk, cMd, cHi);
            if (!backLeg)
            {
                DrawHLine(p, 8, 18, 24, ColArmorSpec);
                SetPx(p, 12, 21, ColRustDark);
            }

            FillBevelBox(p, 5, 6, 18, 19, ColJointDark, cDk, cMd);
            DrawVLine(p, 17, 7, 18, cHi);
            if (!backLeg)
            {
                FillRect(p, 11, 10, 14, 12, ColHazardBase);
                SetPx(p, 7, 14, ColRustBase);
            }

            FillBevelBox(p, 2, 2, 24, 7, ColJointDark, cDk, cMd);
            FillRect(p, 17, 2, 24, 6, cHi);
            DrawHLine(p, 2, 24, 2, ColGrime);

            ApplySilhouetteOutline(p.Pixels, p.W, p.H, ColOutline);
            return p;
        }

        // =========================================================================
        // 2. KINEMATICS FRAME ASSEMBLER (Outputs BOTH Body Buffer & Eye Overlay)
        // =========================================================================
        public static string AssembleFrame(
            BossPartsKit kit,
            BossFramePose pose,
            bool previewOrangeEye,
            out Color32[] bodyBuffer,
            out Color32[] eyeBuffer)
        {
            bodyBuffer = new Color32[FrameW * FrameH];
            eyeBuffer = new Color32[FrameW * FrameH];

            if (pose.ExplodedShatterBody)
            {
                DrawShatteredDeathSequence(bodyBuffer, FrameW, FrameH, kit, pose);
                int sMinY = FindMinOpaqueY(bodyBuffer, FrameW, FrameH);
                if (pose.SnapLowestToZero && sMinY != int.MaxValue && sMinY != 0)
                {
                    ShiftBufferY(bodyBuffer, FrameW, FrameH, -sMinY);
                }
                ComputeBounds(bodyBuffer, FrameW, FrameH, out int sMinX, out int sMaxX, out int sbMinY, out int sbMaxY);
                return $"X=[{sMinX}..{sMaxX}],Y=[{sbMinY}..{sbMaxY}],H={(sbMaxY >= sbMinY ? sbMaxY - sbMinY + 1 : 0)}";
            }

            float hipCenterX = 72f + pose.BodyDx;
            float hipCenterY = 43f + pose.BodyDy;
            Vector2 hipPos = new Vector2(hipCenterX, hipCenterY);

            // Taller, heavier broad-bodied medium mech skeleton!
            Vector2 waistPivot = hipPos + RotateOffset(new Vector2(0f, 6.5f), pose.PelvisAngleDeg);
            float torsoWorldDeg = pose.TorsoAngleDeg;
            Vector2 neckPos = waistPivot + RotateOffset(new Vector2(6.0f, 25.0f), torsoWorldDeg);
            float headWorldDeg = torsoWorldDeg + pose.HeadAngleDeg;

            Vector2 backShoulderPos = waistPivot + RotateOffset(new Vector2(10.0f, 22.0f), torsoWorldDeg);
            Vector2 frontShoulderPos = waistPivot + RotateOffset(new Vector2(-7.0f, 21.5f), torsoWorldDeg);

            float backUpperWorldDeg = torsoWorldDeg + pose.BackUpperArmDeg;
            Vector2 backElbowPos = backShoulderPos + RotateOffset(new Vector2(0f, -15.0f), backUpperWorldDeg);
            float backForearmWorldDeg = backUpperWorldDeg + pose.BackForearmBendDeg;
            Vector2 backHandPos = backElbowPos + RotateOffset(new Vector2(0f, -15.5f), backForearmWorldDeg);
            Vector2 backMuzzleTip = backElbowPos + RotateOffset(new Vector2(2.5f, -35.5f), backForearmWorldDeg);

            float frontUpperWorldDeg = torsoWorldDeg + pose.FrontUpperArmDeg;
            Vector2 frontElbowPos = frontShoulderPos + RotateOffset(new Vector2(0f, -15.0f), frontUpperWorldDeg);
            float frontForearmWorldDeg = frontUpperWorldDeg + pose.FrontForearmBendDeg;
            Vector2 frontHandPos = frontElbowPos + RotateOffset(new Vector2(0f, -15.5f), frontForearmWorldDeg);
            Vector2 frontMuzzleTip = frontElbowPos + RotateOffset(new Vector2(2.5f, -35.5f), frontForearmWorldDeg);

            Vector2 frontHipPos = hipPos + RotateOffset(new Vector2(-4.5f, pose.FrontHipLiftDy), pose.PelvisAngleDeg);
            float frontThighWorldDeg = pose.FrontThighDeg;
            Vector2 frontKneePos = frontHipPos + RotateOffset(new Vector2(0f, -17.5f), frontThighWorldDeg);
            float frontCalfWorldDeg = frontThighWorldDeg + pose.FrontKneeBendDeg;

            Vector2 backHipPos = hipPos + RotateOffset(new Vector2(5.5f, pose.BackHipLiftDy), pose.PelvisAngleDeg);
            float backThighWorldDeg = pose.BackThighDeg;
            Vector2 backKneePos = backHipPos + RotateOffset(new Vector2(0f, -17.5f), backThighWorldDeg);
            float backCalfWorldDeg = backThighWorldDeg + pose.BackKneeBendDeg;

            // Painter's order back -> front
            if (pose.BackArmMode != ArmMode.DetachedGone)
            {
                DrawPart(bodyBuffer, FrameW, FrameH, kit.ArmLeftUpper, backShoulderPos, backUpperWorldDeg);
                PartSprite backFa = pose.BackArmMode == ArmMode.BuiltInSmgDeployed ? kit.ForearmLeftSmg : kit.ForearmLeftRetracted;
                DrawPart(bodyBuffer, FrameW, FrameH, backFa, backElbowPos, backForearmWorldDeg);
            }
            else
            {
                // Far/Left severed arm (if currently falling) and far socket stump MUST draw behind Torso & front legs!
                if (pose.StatusVfx == StatusVfxMode.DetachedArmsFalling)
                {
                    DrawDetachedBackArm(bodyBuffer, FrameW, FrameH, kit, pose, backShoulderPos);
                }
                DrawSeveredShoulderStump(bodyBuffer, FrameW, FrameH, backShoulderPos + new Vector2(10.5f, 0f));
            }

            DrawPart(bodyBuffer, FrameW, FrameH, kit.ThighBack, backHipPos, backThighWorldDeg);
            DrawPart(bodyBuffer, FrameW, FrameH, kit.CalfBack, backKneePos, backCalfWorldDeg);

            if (pose.BoosterFlame)
            {
                Vector2 boosterNozzle = waistPivot + RotateOffset(new Vector2(-17f, 7f), torsoWorldDeg);
                DrawBoosterFlame(bodyBuffer, FrameW, FrameH, boosterNozzle, torsoWorldDeg, pose.BoosterStrength);
            }

            DrawPart(bodyBuffer, FrameW, FrameH, kit.Pelvis, hipPos, pose.PelvisAngleDeg);
            DrawPart(bodyBuffer, FrameW, FrameH, kit.Torso, waistPivot, torsoWorldDeg);

            if (pose.BatonMode == BatonMode.HolsteredOnHip)
            {
                Vector2 holsterPos = waistPivot + RotateOffset(new Vector2(-7.5f, 1.0f), pose.PelvisAngleDeg);
                DrawPart(bodyBuffer, FrameW, FrameH, kit.BatonHolstered, holsterPos, pose.PelvisAngleDeg - 16f);
            }

            DrawPart(bodyBuffer, FrameW, FrameH, kit.ThighFront, frontHipPos, frontThighWorldDeg);
            DrawPart(bodyBuffer, FrameW, FrameH, kit.CalfFront, frontKneePos, frontCalfWorldDeg);

            DrawPart(bodyBuffer, FrameW, FrameH, kit.Head, neckPos, headWorldDeg);
            if (!pose.HideEye)
            {
                PartSprite eyePart = ClonePart(kit.HeadEyeMask);
                if (previewOrangeEye) RemapEyePreviewColors(eyePart.Pixels, pose.DimEye);
                else if (pose.DimEye) DimEyePixels(eyePart.Pixels, 0.35f);
                DrawPart(eyeBuffer, FrameW, FrameH, eyePart, neckPos, headWorldDeg);
            }

            // Open Shield / Unfolding Hinges sit on the Far/Left arm (in front of Torso chest edge, behind Near/Right Baton arm!)
            if (pose.ShieldMode == ShieldMode.OpenOnFrontArm)
            {
                Vector2 shieldAnchor = Vector2.Lerp(backElbowPos, backHandPos, 0.72f) + new Vector2(1.0f, 1.0f) + pose.ShieldOffset;
                DrawPart(bodyBuffer, FrameW, FrameH, kit.ShieldOpen, shieldAnchor, pose.ShieldAngleDeg);
            }
            else if (pose.ShieldMode == ShieldMode.HingeFoldStage1)
            {
                Vector2 openAnchor = Vector2.Lerp(backElbowPos, backHandPos, 0.72f) + new Vector2(1.0f, 1.0f);
                Vector2 foldAnchor = Vector2.Lerp(frontElbowPos, frontHandPos, 0.34f);
                Vector2 midAnchor = Vector2.Lerp(openAnchor, foldAnchor, 0.14f) + pose.ShieldOffset;
                DrawPart(bodyBuffer, FrameW, FrameH, kit.ShieldHinge1, midAnchor, pose.ShieldAngleDeg);
            }
            else if (pose.ShieldMode == ShieldMode.HingeFoldStage2)
            {
                Vector2 openAnchor = Vector2.Lerp(backElbowPos, backHandPos, 0.72f) + new Vector2(1.0f, 1.0f);
                Vector2 foldAnchor = Vector2.Lerp(frontElbowPos, frontHandPos, 0.34f);
                Vector2 midAnchor = Vector2.Lerp(openAnchor, foldAnchor, 0.42f) + pose.ShieldOffset;
                DrawPart(bodyBuffer, FrameW, FrameH, kit.ShieldHinge2, midAnchor, pose.ShieldAngleDeg);
            }

            if (pose.FrontArmMode != ArmMode.DetachedGone)
            {
                DrawPart(bodyBuffer, FrameW, FrameH, kit.ArmRightUpper, frontShoulderPos, frontUpperWorldDeg);
                if (pose.BatonMode == BatonMode.HeldInBackHand)
                {
                    Vector2 batonPivot = frontHandPos + RotateOffset(pose.BatonHandOffset, frontForearmWorldDeg);
                    float batonWorldDeg = frontForearmWorldDeg + pose.BatonRelativeAngleDeg;
                    DrawPart(bodyBuffer, FrameW, FrameH, kit.Baton, batonPivot, batonWorldDeg);
                }
                PartSprite frontFa = pose.FrontArmMode == ArmMode.BuiltInSmgDeployed ? kit.ForearmRightSmg : kit.ForearmRightRetracted;
                DrawPart(bodyBuffer, FrameW, FrameH, frontFa, frontElbowPos, frontForearmWorldDeg);
            }
            else
            {
                // Charred, severed shoulder socket stump with dangling exposed wires (foreground side)
                DrawSeveredShoulderStump(bodyBuffer, FrameW, FrameH, frontShoulderPos);
            }

            if (pose.ShieldMode == ShieldMode.FoldedOnFrontArm)
            {
                // Sleek stacked folded carapace clamped longitudinally along outer edge of front forearm!
                // (-180deg aligns unified +X outer armor straight DOWN/OUTSIDE along horizontal forearm)
                Vector2 forearmCuff = Vector2.Lerp(frontElbowPos, frontHandPos, 0.34f)
                    + RotateOffset(new Vector2(-2.0f, 0f), frontForearmWorldDeg) + pose.ShieldOffset;
                DrawPart(bodyBuffer, FrameW, FrameH, kit.ShieldFolded, forearmCuff, (frontForearmWorldDeg - 180f) + pose.ShieldAngleDeg);
            }

            if (pose.BackMuzzleFlash) DrawMuzzleFlash(bodyBuffer, FrameW, FrameH, backMuzzleTip, backForearmWorldDeg - 90f, pose.MuzzleFlashSize);
            if (pose.FrontMuzzleFlash) DrawMuzzleFlash(bodyBuffer, FrameW, FrameH, frontMuzzleTip, frontForearmWorldDeg - 90f, pose.MuzzleFlashSize);

            DrawMeleeVfx(bodyBuffer, FrameW, FrameH, pose, waistPivot, frontHandPos, backHandPos, batonTipApprox: frontHandPos + RotateOffset(new Vector2(0f, 18f), frontForearmWorldDeg + pose.BatonRelativeAngleDeg), frontForearmWorldDeg + pose.BatonRelativeAngleDeg);
            DrawRangedVfx(bodyBuffer, FrameW, FrameH, pose, waistPivot, frontElbowPos, backElbowPos, frontMuzzleTip, backMuzzleTip, frontForearmWorldDeg, backForearmWorldDeg);
            DrawStatusVfx(bodyBuffer, FrameW, FrameH, kit, pose, waistPivot, frontShoulderPos, backShoulderPos);

            int minY = FindMinOpaqueY(bodyBuffer, FrameW, FrameH);
            if (pose.SnapLowestToZero && minY != int.MaxValue && minY != 0)
            {
                ShiftBufferY(bodyBuffer, FrameW, FrameH, -minY);
                ShiftBufferY(eyeBuffer, FrameW, FrameH, -minY);
            }

            ComputeBounds(bodyBuffer, FrameW, FrameH, out int bMinX, out int bMaxX, out int bMinY, out int bMaxY);
            return $"X=[{bMinX}..{bMaxX}],Y=[{bMinY}..{bMaxY}],H={(bMaxY >= bMinY ? bMaxY - bMinY + 1 : 0)}";
        }

        // =========================================================================
        // 3. PIXEL RASTERIZATION & EXPORT UTILITIES
        // =========================================================================
        public static void DrawPart(Color32[] dst, int dstW, int dstH, PartSprite part, Vector2 worldPivot, float angleDegCCW)
        {
            float rad = angleDegCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            float maxR = Mathf.Sqrt(part.W * part.W + part.H * part.H) + 2f;
            int x0 = Mathf.Max(0, Mathf.FloorToInt(worldPivot.x - maxR));
            int x1 = Mathf.Min(dstW - 1, Mathf.CeilToInt(worldPivot.x + maxR));
            int y0 = Mathf.Max(0, Mathf.FloorToInt(worldPivot.y - maxR));
            int y1 = Mathf.Min(dstH - 1, Mathf.CeilToInt(worldPivot.y + maxR));

            for (int dy = y0; dy <= y1; dy++)
            {
                for (int dx = x0; dx <= x1; dx++)
                {
                    float rx = dx - worldPivot.x;
                    float ry = dy - worldPivot.y;
                    float lx = rx * cos + ry * sin + part.Pivot.x;
                    float ly = -rx * sin + ry * cos + part.Pivot.y;

                    int ix = Mathf.RoundToInt(lx);
                    int iy = Mathf.RoundToInt(ly);
                    if (ix < 0 || ix >= part.W || iy < 0 || iy >= part.H) continue;

                    Color32 src = part.Pixels[iy * part.W + ix];
                    if (src.a == 0) continue;

                    if (src.a == 255) dst[dy * dstW + dx] = src;
                    else AlphaBlendPixel(ref dst[dy * dstW + dx], src);
                }
            }
        }

        public static void PasteComparisonSpriteOnLeft(Color32[] dstFrame, Texture2D sheetTex, Rect rect, int dstBaseX)
        {
            if (sheetTex == null) return;
            int rx = Mathf.RoundToInt(rect.x);
            int ry = Mathf.RoundToInt(rect.y);
            int rw = Mathf.RoundToInt(rect.width);
            int rh = Mathf.RoundToInt(rect.height);

            // Read raw pixels via RenderTexture in case texture isn't readable
            RenderTexture rt = RenderTexture.GetTemporary(sheetTex.width, sheetTex.height, 0, RenderTextureFormat.ARGB32);
            RenderTexture prev = RenderTexture.active;
            Graphics.Blit(sheetTex, rt);
            RenderTexture.active = rt;
            Texture2D readable = new Texture2D(rw, rh, TextureFormat.RGBA32, false);
            // ReadPixels uses top-left? No, ReadPixels expects y from bottom-left on RenderTexture in DX/Editor, Wait: let's read full or use AssetImporter!
            // Actually AssetImporter textures can be read cleanly with ReadPixels from Y = sheetTex.height - ry - rh OR using GetPixels after temp AssetImporter? No, ReadPixels on Blit'd RT matches (rx, ry)!
            readable.ReadPixels(new Rect(rx, ry, rw, rh), 0, 0);
            readable.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);

            Color32[] px = readable.GetPixels32();
            UnityEngine.Object.DestroyImmediate(readable);

            // Find minX and minY to place feet at Y=0 and x cleanly on left!
            int minY = rh;
            int minX = rw;
            for (int y = 0; y < rh; y++)
                for (int x = 0; x < rw; x++)
                    if (px[y * rw + x].a > 10)
                    {
                        if (y < minY) minY = y;
                        if (x < minX) minX = x;
                    }
            if (minY == rh) return;

            for (int y = minY; y < rh; y++)
            {
                int dy = y - minY;
                if (dy < 0 || dy >= FrameH) continue;
                for (int x = minX; x < rw; x++)
                {
                    Color32 c = px[y * rw + x];
                    if (c.a < 10) continue;
                    int dx = dstBaseX + (x - minX);
                    if (dx >= 0 && dx < FrameW)
                    {
                        dstFrame[dy * FrameW + dx] = c;
                    }
                }
            }
        }

        private static void DrawMuzzleFlash(Color32[] dst, int w, int h, Vector2 tip, float dirDegCCW, float sizeScale)
        {
            float rad = dirDegCCW * Mathf.Deg2Rad;
            Vector2 fwd = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            Vector2 right = new Vector2(-fwd.y, fwd.x);
            int len = Mathf.RoundToInt(12f * sizeScale);
            for (int t = 0; t <= len; t++)
            {
                float u = t / (float)Mathf.Max(1, len);
                float halfW = (1f - u) * 4.2f * sizeScale;
                for (int s = -Mathf.CeilToInt(halfW); s <= Mathf.CeilToInt(halfW); s++)
                {
                    Vector2 p = tip + fwd * t + right * s;
                    int px = Mathf.RoundToInt(p.x);
                    int py = Mathf.RoundToInt(p.y);
                    if (px < 0 || px >= w || py < 0 || py >= h) continue;
                    Color32 col = (t < len * 0.45f && Mathf.Abs(s) <= halfW * 0.5f)
                        ? new Color32(0xFF, 0xF4, 0xB8, 0xFF)
                        : new Color32(0xFF, 0x8C, 0x24, 0xEE);
                    dst[py * w + px] = col;
                }
            }
        }

        private static void DrawBoosterFlame(Color32[] dst, int w, int h, Vector2 nozzle, float torsoDeg, float strength)
        {
            float rad = (torsoDeg - 138f) * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
            Vector2 perp = new Vector2(-dir.y, dir.x);
            int len = Mathf.RoundToInt(16f * strength);
            for (int t = 0; t <= len; t++)
            {
                float u = t / (float)Mathf.Max(1, len);
                float hw = (1f - u * 0.85f) * 3.5f * strength;
                for (int s = -Mathf.CeilToInt(hw); s <= Mathf.CeilToInt(hw); s++)
                {
                    int px = Mathf.RoundToInt(nozzle.x + dir.x * t + perp.x * s);
                    int py = Mathf.RoundToInt(nozzle.y + dir.y * t + perp.y * s);
                    if (px < 0 || px >= w || py < 0 || py >= h) continue;
                    Color32 c = u < 0.4f
                        ? new Color32(0x9E, 0xF4, 0xFF, 0xFF)
                        : new Color32(0x2E, 0xA8, 0xFF, 0xDC);
                    dst[py * w + px] = c;
                }
            }
        }

        private static void DrawMeleeVfx(Color32[] dst, int w, int h, BossFramePose pose, Vector2 torsoPivotApprox, Vector2 frontHandPos, Vector2 backHandPos, Vector2 batonTipApprox, float batonWorldDeg)
        {
            if (pose.MeleeVfx == MeleeVfxMode.None) return;
            float sc = pose.MeleeVfxScale > 0.05f ? pose.MeleeVfxScale : 1f;
            Vector2 c;

            switch (pose.MeleeVfx)
            {
                case MeleeVfxMode.ShieldBashWave:
                    // Vertical cyan-white kinetic force crescent ahead of +X shield face
                    c = torsoPivotApprox + new Vector2(36f, 6f) + pose.MeleeVfxOffset;
                    DrawCrescentArc(dst, w, h, c, 20f * sc, 4.2f, -52f, 52f,
                        new Color32(0xE8, 0xFF, 0xFF, 0xFF), new Color32(0x45, 0xD4, 0xFF, 0xE6));
                    break;

                case MeleeVfxMode.ShoulderRamShock:
                    // Aggressive heavy amber-white kinetic shock cone right in front of shoulder prow
                    c = torsoPivotApprox + new Vector2(20f, 10f) + pose.MeleeVfxOffset;
                    DrawCrescentArc(dst, w, h, c, 18f * sc, 4.4f, -42f, 42f,
                        new Color32(0xFF, 0xF0, 0xB0, 0xFF), new Color32(0xFF, 0x8A, 0x20, 0xE6));
                    break;

                case MeleeVfxMode.ChargeSpeedStreak:
                    // Subtle low dust/ground skid streaks right behind rear boot (keeps upper torso silhouette 100% clean)
                    DrawSpeedStreak(dst, w, h, new Vector2(torsoPivotApprox.x - 36f, 8f) + pose.MeleeVfxOffset, 15, new Color32(0x7C, 0x88, 0x98, 0xB8));
                    DrawSpeedStreak(dst, w, h, new Vector2(torsoPivotApprox.x - 32f, 5f) + pose.MeleeVfxOffset, 11, new Color32(0xB8, 0xC4, 0xD4, 0xA8));
                    break;

                case MeleeVfxMode.FloorSlamGoldSpark:
                    // Gold/amber floor smash burst directly under grounded baton tip
                    c = new Vector2(batonTipApprox.x + 2f, Mathf.Max(6f, batonTipApprox.y)) + pose.MeleeVfxOffset;
                    DrawImpactStar(dst, w, h, c, 12f * sc,
                        new Color32(0xFF, 0xF8, 0xC2, 0xFF), new Color32(0xFF, 0xB0, 0x28, 0xEC));
                    break;

                case MeleeVfxMode.BatonCleaveCyan:
                    // Attached downward swing fan anchored to baton pivot sweeping from overhead down to current blade angle
                    c = frontHandPos + pose.MeleeVfxOffset;
                    DrawAttachedSlashTrail(dst, w, h, c, batonWorldDeg, +54f, 11f, 24f * sc,
                        new Color32(0xFF, 0xFF, 0xFF, 0xF0), new Color32(0x52, 0xDB, 0xFF, 0xD8));
                    break;

                case MeleeVfxMode.SlashSweepOrange:
                    // Attached fiery orange horizontal cleave wedge trailing directly off Baton Swing
                    c = frontHandPos + pose.MeleeVfxOffset;
                    DrawAttachedSlashTrail(dst, w, h, c, batonWorldDeg, -56f, 11f, 25f * sc,
                        new Color32(0xFF, 0xE8, 0xA8, 0xF0), new Color32(0xFF, 0x5A, 0x1F, 0xDE));
                    break;

                case MeleeVfxMode.SlashUppercutAmber:
                    // Attached rising amber uppercut wedge trailing directly behind upward baton sweep
                    c = frontHandPos + pose.MeleeVfxOffset;
                    DrawAttachedSlashTrail(dst, w, h, c, batonWorldDeg, -62f, 11f, 26f * sc,
                        new Color32(0xFF, 0xF4, 0xC2, 0xF2), new Color32(0xFF, 0x9A, 0x22, 0xE2));
                    break;

                case MeleeVfxMode.GroundShockwaveTwin:
                    // Cyan ground rupture center burst + twin floor-hugging shock plumes shooting -X and +X!
                    c = new Vector2(torsoPivotApprox.x + 10f, 6f) + pose.MeleeVfxOffset;
                    DrawImpactStar(dst, w, h, c + new Vector2(0f, 4f), 13f * sc,
                        new Color32(0xE8, 0xFF, 0xFF, 0xFF), new Color32(0x28, 0xD8, 0xFF, 0xF0));
                    DrawFloorPlume(dst, w, h, c + new Vector2(9f, 0f), 1, Mathf.RoundToInt(25f * sc),
                        new Color32(0xD8, 0xFF, 0xFF, 0xFF), new Color32(0x28, 0xD8, 0xFF, 0xE8));
                    DrawFloorPlume(dst, w, h, c + new Vector2(-9f, 0f), -1, Mathf.RoundToInt(25f * sc),
                        new Color32(0xD8, 0xFF, 0xFF, 0xFF), new Color32(0x28, 0xD8, 0xFF, 0xE8));
                    break;
            }
        }

        private static void DrawRangedVfx(Color32[] dst, int w, int h, BossFramePose pose, Vector2 waistPivot, Vector2 frontElbowPos, Vector2 backElbowPos, Vector2 frontMuzzleTip, Vector2 backMuzzleTip, float frontForearmWorldDeg, float backForearmWorldDeg)
        {
            if (pose.RangedVfx == RangedVfxMode.None) return;
            float sc = pose.RangedVfxScale > 0.05f ? pose.RangedVfxScale : 1f;

            switch (pose.RangedVfx)
            {
                case RangedVfxMode.LaserSightRed:
                {
                    // Crisp red targeting laser beam projecting ahead (+X) of leading muzzle during 0.28s telegraph
                    Vector2 tip = backMuzzleTip + new Vector2(1f, 0f) + pose.RangedVfxOffset;
                    float rad = (backForearmWorldDeg - 90f) * Mathf.Deg2Rad;
                    Vector2 fwd = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                    // Emitter glow dot at muzzle tip
                    for (int oy = -1; oy <= 1; oy++)
                        for (int ox = -1; ox <= 1; ox++)
                        {
                            int px = Mathf.RoundToInt(tip.x + ox);
                            int py = Mathf.RoundToInt(tip.y + oy);
                            if (px >= 0 && px < w && py >= 0 && py < h)
                                dst[py * w + px] = (ox == 0 && oy == 0) ? new Color32(0xFF, 0xEE, 0xEE, 0xFF) : new Color32(0xFF, 0x24, 0x24, 0xE8);
                        }
                    int beamLen = Mathf.RoundToInt(12f * sc);
                    for (int t = 1; t <= beamLen; t++)
                    {
                        int px = Mathf.RoundToInt(tip.x + fwd.x * t);
                        int py = Mathf.RoundToInt(tip.y + fwd.y * t);
                        if (px >= 0 && px < w && py >= 0 && py < h)
                            dst[py * w + px] = t < 5 ? new Color32(0xFF, 0x62, 0x54, 0xF4) : new Color32(0xF0, 0x1E, 0x1E, 0xC8);
                    }
                    break;
                }
                case RangedVfxMode.BoosterMisfireSparks:
                {
                    Vector2 nozzle = waistPivot + RotateOffset(new Vector2(-17f, 7f), pose.TorsoAngleDeg) + pose.RangedVfxOffset;
                    DrawImpactStar(dst, w, h, nozzle, 10.5f * sc,
                        new Color32(0xFF, 0xEE, 0xA8, 0xFF), new Color32(0xFF, 0x7A, 0x18, 0xF0));
                    break;
                }
                case RangedVfxMode.BarrelOverheatGlow:
                {
                    DrawBarrelHeatEmber(dst, w, h, frontMuzzleTip, frontForearmWorldDeg - 90f, sc);
                    DrawBarrelHeatEmber(dst, w, h, backMuzzleTip, backForearmWorldDeg - 90f, sc * 0.9f);
                    break;
                }
                case RangedVfxMode.BarrelSteamCool:
                {
                    DrawBarrelHeatEmber(dst, w, h, frontMuzzleTip, frontForearmWorldDeg - 90f, sc * 0.7f);
                    Vector2 steamOriginF = Vector2.Lerp(frontElbowPos, frontMuzzleTip, 0.72f) + pose.RangedVfxOffset;
                    Vector2 steamOriginB = Vector2.Lerp(backElbowPos, backMuzzleTip, 0.72f) + pose.RangedVfxOffset;
                    DrawSteamPuffCluster(dst, w, h, steamOriginF, sc);
                    DrawSteamPuffCluster(dst, w, h, steamOriginB + new Vector2(2f, 3f), sc * 0.85f);
                    break;
                }
            }
        }

        private static void DrawBarrelHeatEmber(Color32[] dst, int w, int h, Vector2 tip, float dirDeg, float strength)
        {
            float rad = dirDeg * Mathf.Deg2Rad;
            Vector2 back = new Vector2(-Mathf.Cos(rad), -Mathf.Sin(rad));
            Vector2 perp = new Vector2(-back.y, back.x);
            int len = Mathf.RoundToInt(11f * strength);
            for (int t = 0; t <= len; t++)
            {
                for (int s = -2; s <= 2; s++)
                {
                    int px = Mathf.RoundToInt(tip.x + back.x * t + perp.x * s);
                    int py = Mathf.RoundToInt(tip.y + back.y * t + perp.y * s);
                    if (px < 0 || px >= w || py < 0 || py >= h) continue;
                    if (dst[py * w + px].a < 128) continue;
                    Color32 glow = t < 5
                        ? new Color32(0xFF, 0x6A, 0x22, 0xC0)
                        : new Color32(0xE8, 0x24, 0x18, 0x98);
                    AlphaBlendPixel(ref dst[py * w + px], glow);
                }
            }
        }

        private static void DrawSteamPuffCluster(Color32[] dst, int w, int h, Vector2 origin, float sc)
        {
            Vector2[] puffs =
            {
                origin + new Vector2(0f, 4f * sc),
                origin + new Vector2(-2f, 9f * sc),
                origin + new Vector2(3f, 13f * sc)
            };
            float[] radii = { 2.6f * sc, 3.2f * sc, 2.2f * sc };
            for (int p = 0; p < puffs.Length; p++)
            {
                int rCeil = Mathf.CeilToInt(radii[p]);
                for (int dy = -rCeil; dy <= rCeil; dy++)
                {
                    for (int dx = -rCeil; dx <= rCeil; dx++)
                    {
                        if (dx * dx + dy * dy > radii[p] * radii[p]) continue;
                        int px = Mathf.RoundToInt(puffs[p].x + dx);
                        int py = Mathf.RoundToInt(puffs[p].y + dy);
                        if (px < 0 || px >= w || py < 0 || py >= h) continue;
                        Color32 col = (p == 0 || dx * dx + dy * dy < radii[p] * radii[p] * 0.45f)
                            ? new Color32(0xEC, 0xF4, 0xF8, 0xDC)
                            : new Color32(0xB4, 0xC2, 0xCE, 0xB8);
                        AlphaBlendPixel(ref dst[py * w + px], col);
                    }
                }
            }
        }

        private static void DrawDetachedBackArm(Color32[] dst, int w, int h, BossPartsKit kit, BossFramePose pose, Vector2 backShoulderPos)
        {
            // Far/Left severed arm falls BEHIND the torso/legs so its shoulder stays naturally occluded by the chest
            float t = Mathf.Clamp01(pose.StatusVfxScale);
            float bUpperDeg = Mathf.Lerp(18f, 38f, t);
            float bBendDeg = Mathf.Lerp(40f, 16f, t);
            Vector2 bSh = backShoulderPos + new Vector2(6f + t * 3f, -6f - t * 26f);
            Vector2 bEl = bSh + RotateOffset(new Vector2(0f, -15f), bUpperDeg);
            DrawPart(dst, w, h, kit.ArmLeftUpper, bSh, bUpperDeg);
            DrawPart(dst, w, h, kit.ForearmLeftSmg, bEl, bUpperDeg + bBendDeg);
        }

        private struct ShatterPieceSpec
        {
            public PartSprite Part;
            public Vector2 StartPos;
            public Vector2 LandPos;
            public float ArcHeight;
            public float StartAngle;
            public float LandAngle;
            public bool BehindLayer;
        }

        private static void SplitTorsoJagged(PartSprite torso, out PartSprite rearChunk, out PartSprite frontChunk)
        {
            rearChunk = NewPart(torso.W, torso.H, 16f, 22f);
            frontChunk = NewPart(torso.W, torso.H, 38f, 24f);

            for (int y = 0; y < torso.H; y++)
            {
                int cutX = 25 + ((y * 7) % 5) - 2; // jagged diagonal/notched tear seam ~X=23..27
                for (int x = 0; x < torso.W; x++)
                {
                    Color32 px = torso.Pixels[y * torso.W + x];
                    if (px.a == 0) continue;

                    if (x <= cutX)
                    {
                        bool tornEdge = (cutX - x) <= 1;
                        rearChunk.Pixels[y * torso.W + x] = tornEdge
                            ? ((y % 4 == 0) ? ColHazardBase : ColOutline)
                            : px;
                    }
                    else
                    {
                        bool tornEdge = (x - cutX) <= 1;
                        frontChunk.Pixels[y * torso.W + x] = tornEdge
                            ? ((y % 5 == 0) ? ColRustBase : ColOutline)
                            : px;
                    }
                }
            }
        }

        private static void DrawSolidCircle(Color32[] dst, int w, int h, Vector2 c, float radius, Color32 col)
        {
            int rCeil = Mathf.CeilToInt(radius) + 1;
            float r2 = radius * radius;
            for (int dy = -rCeil; dy <= rCeil; dy++)
            {
                for (int dx = -rCeil; dx <= rCeil; dx++)
                {
                    if (dx * dx + dy * dy > r2) continue;
                    int px = Mathf.RoundToInt(c.x + dx);
                    int py = Mathf.RoundToInt(c.y + dy);
                    if (px < 0 || px >= w || py < 0 || py >= h) continue;
                    AlphaBlendPixel(ref dst[py * w + px], col);
                }
            }
        }

        private static void DrawMegaExplosionBlast(Color32[] dst, int w, int h, Vector2 center, float intensity)
        {
            // Unified multi-pass jagged fireball cloud (all outline -> all rim -> all mid -> all core) so lobes fuse seamlessly!
            Color32 cOutline = new Color32(0x3A, 0x12, 0x10, 0xF2);
            Color32 cRim = new Color32(0xEA, 0x38, 0x14, 0xFB);
            Color32 cMid = new Color32(0xFF, 0x8E, 0x1E, 0xFF);
            Color32 cCore = new Color32(0xFF, 0xF8, 0xC4, 0xFF);

            Vector2[] lobeOffsets =
            {
                new Vector2(0f, 0f),
                new Vector2(-11f, 7f),
                new Vector2(12f, 5f),
                new Vector2(-9f, -8f),
                new Vector2(10f, -7f),
                new Vector2(1f, 13f),
                new Vector2(-2f, -12f),
                new Vector2(-17f, -1f),
                new Vector2(17f, 1f),
                new Vector2(-14f, 12f),
                new Vector2(14f, 11f)
            };
            float[] lobeRadii = { 17f, 11.5f, 11.5f, 10.5f, 10.5f, 9.5f, 9.0f, 8.0f, 8.0f, 6.5f, 6.5f };

            // Pass 1: dark blast outline silhouette
            for (int i = 0; i < lobeOffsets.Length; i++)
                DrawSolidCircle(dst, w, h, center + lobeOffsets[i] * intensity, lobeRadii[i] * intensity + 1.8f, cOutline);
            // Pass 2: unified crimson-orange outer fireball
            for (int i = 0; i < lobeOffsets.Length; i++)
                DrawSolidCircle(dst, w, h, center + lobeOffsets[i] * intensity, lobeRadii[i] * intensity, cRim);
            // Pass 3: unified fiery orange-gold middle plasma
            for (int i = 0; i < lobeOffsets.Length; i++)
                DrawSolidCircle(dst, w, h, center + lobeOffsets[i] * intensity, lobeRadii[i] * 0.72f * intensity, cMid);
            // Pass 4: blinding white-gold center plasma + sharp shock rays
            for (int i = 0; i < 7; i++)
                DrawSolidCircle(dst, w, h, center + lobeOffsets[i] * (intensity * 0.75f), lobeRadii[i] * 0.42f * intensity, cCore);

            DrawImpactStar(dst, w, h, center, 28f * intensity, cCore, cMid);
        }

        private static void DrawScrapShardsAndWires(Color32[] dst, int w, int h, float p)
        {
            // Smaller armor fragments, caution plates, broken bolts & scorched sparks scattering across X=[18..128]
            Vector2[] starts =
            {
                new Vector2(68, 44), new Vector2(74, 46), new Vector2(65, 38), new Vector2(78, 40),
                new Vector2(70, 50), new Vector2(73, 35), new Vector2(64, 48), new Vector2(80, 44),
                new Vector2(67, 32), new Vector2(76, 48)
            };
            Vector2[] lands =
            {
                new Vector2(20, 3), new Vector2(39, 2), new Vector2(53, 5), new Vector2(68, 2),
                new Vector2(81, 4), new Vector2(96, 2), new Vector2(107, 4), new Vector2(126, 3),
                new Vector2(45, 7), new Vector2(118, 6)
            };
            float[] arcs = { 28f, 34f, 40f, 24f, 44f, 36f, 32f, 26f, 38f, 30f };
            Color32[] cols =
            {
                ColArmorHi, ColHazardBase, ColArmorDark, ColRustBase, ColJointHi,
                ColHazardHi, ColArmorBase, ColJointDark, ColArmorSpec, ColHazardBase
            };

            float arcEnv = Mathf.Sin(Mathf.Clamp01(p) * Mathf.PI);
            for (int i = 0; i < starts.Length; i++)
            {
                Vector2 pos = Vector2.Lerp(starts[i], lands[i], p);
                pos.y += arcs[i] * arcEnv;
                int ix = Mathf.RoundToInt(pos.x);
                int iy = Mathf.RoundToInt(pos.y);
                int halfW = (i % 3 == 0) ? 2 : 1;
                FillSolidBox(dst, w, h, ix - halfW - 1, iy - 2, ix + halfW + 1, iy + 2, ColOutline);
                FillSolidBox(dst, w, h, ix - halfW, iy - 1, ix + halfW, iy + 1, cols[i]);
            }
        }

        private static void DrawShatteredDeathSequence(Color32[] dst, int w, int h, BossPartsKit kit, BossFramePose pose)
        {
            float p = Mathf.Clamp01(pose.ShatterProgress);
            bool armless = (pose.FrontArmMode == ArmMode.DetachedGone);

            SplitTorsoJagged(kit.Torso, out PartSprite torsoRearChunk, out PartSprite torsoFrontChunk);

            var pieces = new System.Collections.Generic.List<ShatterPieceSpec>
            {
                new ShatterPieceSpec
                {
                    Part = kit.ThighBack,
                    StartPos = new Vector2(72, 42), LandPos = new Vector2(26, 7),
                    ArcHeight = 24f, StartAngle = -10f, LandAngle = 82f, BehindLayer = true
                },
                new ShatterPieceSpec
                {
                    Part = kit.CalfBack,
                    StartPos = new Vector2(74, 34), LandPos = new Vector2(118, 6),
                    ArcHeight = 22f, StartAngle = -20f, LandAngle = -88f, BehindLayer = true
                },
                new ShatterPieceSpec
                {
                    Part = kit.Pelvis,
                    StartPos = new Vector2(70, 40), LandPos = new Vector2(61, 11),
                    ArcHeight = 26f, StartAngle = 0f, LandAngle = 162f, BehindLayer = true
                },
                new ShatterPieceSpec
                {
                    Part = torsoRearChunk,
                    StartPos = new Vector2(64, 48), LandPos = new Vector2(43, 14),
                    ArcHeight = 32f, StartAngle = 15f, LandAngle = 112f, BehindLayer = false
                },
                new ShatterPieceSpec
                {
                    Part = torsoFrontChunk,
                    StartPos = new Vector2(78, 50), LandPos = new Vector2(86, 15),
                    ArcHeight = 36f, StartAngle = -15f, LandAngle = -102f, BehindLayer = false
                },
                new ShatterPieceSpec
                {
                    Part = kit.ThighFront,
                    StartPos = new Vector2(68, 38), LandPos = new Vector2(97, 8),
                    ArcHeight = 18f, StartAngle = 20f, LandAngle = -78f, BehindLayer = false
                },
                new ShatterPieceSpec
                {
                    Part = kit.CalfFront,
                    StartPos = new Vector2(70, 26), LandPos = new Vector2(33, 6),
                    ArcHeight = 16f, StartAngle = 10f, LandAngle = 92f, BehindLayer = true
                },
                new ShatterPieceSpec
                {
                    Part = kit.Head,
                    StartPos = new Vector2(76, 62), LandPos = new Vector2(111, 10),
                    ArcHeight = 34f, StartAngle = -8f, LandAngle = -118f, BehindLayer = false
                }
            };

            if (!armless)
            {
                pieces.Add(new ShatterPieceSpec
                {
                    Part = kit.ArmLeftUpper,
                    StartPos = new Vector2(78, 56), LandPos = new Vector2(54, 7),
                    ArcHeight = 38f, StartAngle = 35f, LandAngle = 134f, BehindLayer = true
                });
                pieces.Add(new ShatterPieceSpec
                {
                    Part = kit.ForearmRightRetracted,
                    StartPos = new Vector2(66, 48), LandPos = new Vector2(101, 13),
                    ArcHeight = 30f, StartAngle = -25f, LandAngle = -54f, BehindLayer = false
                });
            }

            // Secondary blast smoke behind pieces during F3-F4
            if (p >= 0.25f && p <= 0.88f)
            {
                float smokeFactor = 1f - Mathf.Abs(p - 0.54f) / 0.36f;
                if (smokeFactor > 0f)
                {
                    DrawSolidCircle(dst, w, h, new Vector2(72, 42), 18f * smokeFactor, new Color32(0x4C, 0x4A, 0x52, 0xA8));
                    DrawSolidCircle(dst, w, h, new Vector2(62, 46), 12f * smokeFactor, new Color32(0x6E, 0x64, 0x62, 0x9C));
                    DrawSolidCircle(dst, w, h, new Vector2(82, 44), 12f * smokeFactor, new Color32(0x6E, 0x64, 0x62, 0x9C));
                }
            }

            float arcEnv = Mathf.Sin(p * Mathf.PI);
            // Draw back pieces then front pieces
            for (int pass = 0; pass < 2; pass++)
            {
                bool drawBehind = (pass == 0);
                for (int i = 0; i < pieces.Count; i++)
                {
                    if (pieces[i].BehindLayer != drawBehind) continue;
                    Vector2 pos = Vector2.Lerp(pieces[i].StartPos, pieces[i].LandPos, p);
                    pos.y += pieces[i].ArcHeight * arcEnv;
                    float ang = Mathf.Lerp(pieces[i].StartAngle, pieces[i].LandAngle, p);
                    DrawPart(dst, w, h, pieces[i].Part, pos, ang);
                }
            }

            DrawScrapShardsAndWires(dst, w, h, p);

            // F2 MEGA BLAST fireball & shock sparks on top of dispersing shards!
            if (p < 0.28f)
            {
                DrawMegaExplosionBlast(dst, w, h, new Vector2(72f, 44f), 1.18f);
            }
            else if (p < 0.60f)
            {
                DrawImpactStar(dst, w, h, new Vector2(72f, 48f), 16f,
                    new Color32(0xFF, 0xEA, 0x9E, 0xEE), new Color32(0xFF, 0x5E, 0x18, 0xD8));
                DrawImpactStar(dst, w, h, new Vector2(56f, 36f), 9f,
                    new Color32(0xFF, 0xE0, 0x88, 0xDF), new Color32(0xE8, 0x4A, 0x16, 0xC8));
            }
            else if (p >= 0.72f)
            {
                // Smoldering wreckage smoke plumes from scattered rear/front hull chunks
                if (pose.StatusVfx == StatusVfxMode.WreckSmoke)
                {
                    float sc = pose.StatusVfxScale > 0.05f ? pose.StatusVfxScale : 1f;
                    DrawSteamPuffCluster(dst, w, h, new Vector2(44f, 16f) + pose.StatusVfxOffset, sc);
                    DrawSteamPuffCluster(dst, w, h, new Vector2(88f, 15f) + pose.StatusVfxOffset * 0.7f, sc * 0.85f);
                }
            }
        }

        private static void DrawStatusVfx(Color32[] dst, int w, int h, BossPartsKit kit, BossFramePose pose, Vector2 waistPivot, Vector2 frontShoulderPos, Vector2 backShoulderPos)
        {
            if (pose.StatusVfx == StatusVfxMode.None) return;
            float sc = pose.StatusVfxScale > 0.05f ? pose.StatusVfxScale : 1f;

            switch (pose.StatusVfx)
            {
                case StatusVfxMode.DetachedArmsFalling:
                {
                    // Near/Right severed SMG arm falls in foreground (Left/Back arm is drawn behind Torso in AssembleFrame)
                    float t = Mathf.Clamp01(pose.StatusVfxScale);

                    float fUpperDeg = Mathf.Lerp(-16f, -70f, t);
                    float fBendDeg = Mathf.Lerp(56f, 26f, t);
                    Vector2 fSh = frontShoulderPos + new Vector2(-14f - t * 12f, -8f - t * 26f);
                    Vector2 fEl = fSh + RotateOffset(new Vector2(0f, -15f), fUpperDeg);
                    DrawPart(dst, w, h, kit.ArmRightUpper, fSh, fUpperDeg);
                    DrawPart(dst, w, h, kit.ForearmRightSmg, fEl, fUpperDeg + fBendDeg);

                    // Residual explosion spark on the camera-facing foreground shoulder socket only (side/3-4 view)
                    if (t < 0.8f)
                    {
                        float s = 9.5f * (1f - t * 0.72f);
                        DrawImpactStar(dst, w, h, frontShoulderPos, s,
                            new Color32(0xFF, 0xF0, 0xA8, 0xFF), new Color32(0xFF, 0x72, 0x1A, 0xEA));
                    }
                    break;
                }
                case StatusVfxMode.ShieldShatterBlue:
                {
                    // Blue electric shield break burst + flying metallic armor fragments
                    Vector2 c = waistPivot + new Vector2(18f, 12f) + pose.StatusVfxOffset;
                    DrawImpactStar(dst, w, h, c, 15f * sc,
                        new Color32(0xE8, 0xFF, 0xFF, 0xFF), new Color32(0x36, 0xC8, 0xFF, 0xF2));
                    Vector2[] shards =
                    {
                        c + new Vector2(11f * sc, 14f * sc),
                        c + new Vector2(16f * sc, -4f * sc),
                        c + new Vector2(6f * sc, -15f * sc),
                        c + new Vector2(-5f * sc, 17f * sc)
                    };
                    foreach (Vector2 s in shards)
                    {
                        FillSolidBox(dst, w, h, Mathf.RoundToInt(s.x) - 1, Mathf.RoundToInt(s.y) - 1,
                            Mathf.RoundToInt(s.x) + 1, Mathf.RoundToInt(s.y) + 1, new Color32(0x52, 0xB8, 0xE8, 0xFF));
                    }
                    break;
                }
                case StatusVfxMode.BerserkCrimsonSpark:
                {
                    Vector2 c = waistPivot + new Vector2(8f, 14f) + pose.StatusVfxOffset;
                    DrawImpactStar(dst, w, h, c, 11f * sc,
                        new Color32(0xFF, 0xEA, 0x9C, 0xFF), new Color32(0xFF, 0x3A, 0x1A, 0xEE));
                    break;
                }
                case StatusVfxMode.ArmBlowoutSparks:
                {
                    // Side/3-4 view: render single blowout flash on the foreground camera-facing shoulder
                    DrawImpactStar(dst, w, h, frontShoulderPos + pose.StatusVfxOffset, 11.5f * sc,
                        new Color32(0xFF, 0xF0, 0xA8, 0xFF), new Color32(0xFF, 0x72, 0x1A, 0xF0));
                    break;
                }
                case StatusVfxMode.CoreDeathExplosion:
                {
                    Vector2 c = waistPivot + new Vector2(4f, 12f) + pose.StatusVfxOffset;
                    DrawImpactStar(dst, w, h, c, 18f * sc,
                        new Color32(0xFF, 0xFC, 0xD8, 0xFF), new Color32(0xFF, 0x4E, 0x18, 0xF6));
                    DrawImpactStar(dst, w, h, c + new Vector2(-8f, 6f), 11f * sc,
                        new Color32(0xFF, 0xD8, 0x80, 0xFF), new Color32(0xFF, 0x88, 0x24, 0xE8));
                    break;
                }
                case StatusVfxMode.WreckSmoke:
                {
                    Vector2 origin = waistPivot + new Vector2(4f, 8f) + pose.StatusVfxOffset;
                    DrawSteamPuffCluster(dst, w, h, origin, sc);
                    break;
                }
            }
        }

        private static void DrawSeveredShoulderStump(Color32[] dst, int w, int h, Vector2 shoulderPos)
        {
            int cx = Mathf.RoundToInt(shoulderPos.x);
            int cy = Mathf.RoundToInt(shoulderPos.y);
            // Jagged scorched black-charcoal socket ring + steel pin + torn copper/amber wires
            FillSolidBox(dst, w, h, cx - 4, cy - 4, cx + 4, cy + 4, ColOutline);
            FillSolidBox(dst, w, h, cx - 3, cy - 3, cx + 3, cy + 3, ColGrime);
            FillSolidBox(dst, w, h, cx - 2, cy - 2, cx + 1, cy + 1, ColJointDark);
            SetPixelSafe(dst, w, h, cx + 2, cy - 2, ColHazardBase);
            SetPixelSafe(dst, w, h, cx + 1, cy - 3, ColRustBase);
            SetPixelSafe(dst, w, h, cx - 2, cy - 4, ColJointHi);
        }

        public static void SetPixelSafe(Color32[] dst, int w, int h, int x, int y, Color32 col)
        {
            if (x >= 0 && x < w && y >= 0 && y < h) dst[y * w + x] = col;
        }

        public static void FillSolidBox(Color32[] dst, int w, int h, int x0, int y0, int x1, int y1, Color32 col)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(h - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(w - 1, x1); x++)
                    dst[y * w + x] = col;
        }

        private static void DrawAttachedSlashTrail(Color32[] dst, int w, int h, Vector2 handPivot, float batonWorldDeg, float trailSweepDeg, float innerR, float outerR, Color32 leadingCol, Color32 tailCol)
        {
            // Remember Baton spine at 0 deg points +Y (90 deg in standard math coordinates!), so blade direction is (batonWorldDeg + 90 deg)
            float leadDeg = batonWorldDeg + 90f;
            float tailDeg = leadDeg + trailSweepDeg;
            int angSteps = 44;
            for (int i = 0; i <= angSteps; i++)
            {
                float u = i / (float)angSteps; // 0 = faint tail, 1 = bright leading edge right at the baton!
                float rad = Mathf.Lerp(tailDeg, leadDeg, u) * Mathf.Deg2Rad;
                Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                float rStart = Mathf.Lerp(outerR - 2.5f, innerR, u * u);
                for (float r = rStart; r <= outerR; r += 0.65f)
                {
                    int px = Mathf.RoundToInt(handPivot.x + dir.x * r);
                    int py = Mathf.RoundToInt(handPivot.y + dir.y * r);
                    if (px < 0 || px >= w || py < 0 || py >= h) continue;
                    bool brightEdge = u > 0.78f || r > outerR - 2.2f;
                    Color32 col = brightEdge ? leadingCol : tailCol;
                    col.a = (byte)Mathf.RoundToInt(col.a * (0.28f + 0.72f * u));
                    AlphaBlendPixel(ref dst[py * w + px], col);
                }
            }
        }

        private static void DrawCrescentArc(Color32[] dst, int w, int h, Vector2 center, float radius, float thickness, float startDeg, float endDeg, Color32 coreCol, Color32 outerCol)
        {
            int steps = 56;
            for (int i = 0; i <= steps; i++)
            {
                float u = i / (float)steps;
                float ang = Mathf.Lerp(startDeg, endDeg, u) * Mathf.Deg2Rad;
                float taper = Mathf.Sin(u * Mathf.PI);
                float halfT = Mathf.Max(0.8f, thickness * 0.5f * taper);
                Vector2 dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));

                for (float r = radius - halfT; r <= radius + halfT; r += 0.65f)
                {
                    int px = Mathf.RoundToInt(center.x + dir.x * r);
                    int py = Mathf.RoundToInt(center.y + dir.y * r);
                    if (px < 0 || px >= w || py < 0 || py >= h) continue;
                    bool isCore = Mathf.Abs(r - radius) <= halfT * 0.45f && u > 0.18f && u < 0.85f;
                    Color32 col = isCore ? coreCol : outerCol;
                    dst[py * w + px] = col;
                }
            }
        }

        private static void DrawImpactStar(Color32[] dst, int w, int h, Vector2 center, float radius, Color32 coreCol, Color32 outerCol)
        {
            float[] dirsDeg = { 0f, 32f, 70f, 110f, 148f, 180f, 225f, 315f };
            foreach (float d in dirsDeg)
            {
                float rad = d * Mathf.Deg2Rad;
                Vector2 v = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad));
                Vector2 perp = new Vector2(-v.y, v.x);
                int maxT = Mathf.RoundToInt(radius);
                for (int t = 0; t <= maxT; t++)
                {
                    float u = t / (float)Mathf.Max(1, maxT);
                    float hw = (1f - u) * 2.1f;
                    for (int s = -Mathf.RoundToInt(hw); s <= Mathf.RoundToInt(hw); s++)
                    {
                        int px = Mathf.RoundToInt(center.x + v.x * t + perp.x * s);
                        int py = Mathf.RoundToInt(center.y + v.y * t + perp.y * s);
                        if (px < 0 || px >= w || py < 0 || py >= h) continue;
                        dst[py * w + px] = u < 0.45f ? coreCol : outerCol;
                    }
                }
            }
        }

        private static void DrawSpeedStreak(Color32[] dst, int w, int h, Vector2 start, int len, Color32 col)
        {
            for (int t = 0; t < len; t++)
            {
                int px = Mathf.RoundToInt(start.x + t);
                int py = Mathf.RoundToInt(start.y);
                if (px >= 0 && px < w && py >= 0 && py < h) dst[py * w + px] = col;
                if (t > len / 3 && py + 1 < h && px >= 0 && px < w) dst[(py + 1) * w + px] = col;
            }
        }

        private static void DrawFloorPlume(Color32[] dst, int w, int h, Vector2 origin, int dirX, int length, Color32 coreCol, Color32 outerCol)
        {
            for (int t = 0; t <= length; t++)
            {
                float u = t / (float)Mathf.Max(1, length);
                float maxY = Mathf.Sin(u * Mathf.PI) * 9f + (1f - u) * 5f;
                int px = Mathf.RoundToInt(origin.x + dirX * t);
                if (px < 0 || px >= w) continue;
                for (int yOff = 0; yOff <= Mathf.CeilToInt(maxY); yOff++)
                {
                    int py = Mathf.RoundToInt(origin.y) + yOff;
                    if (py < 0 || py >= h) continue;
                    Color32 col = (yOff <= maxY * 0.42f && u > 0.2f) ? coreCol : outerCol;
                    dst[py * w + px] = col;
                }
            }
        }

        public static void ApplySilhouetteOutline(Color32[] buf, int w, int h, Color32 outlineCol)
        {
            var copy = (Color32[])buf.Clone();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (copy[y * w + x].a > 128) continue;
                    bool touch =
                        (x > 0 && copy[y * w + (x - 1)].a > 128) ||
                        (x < w - 1 && copy[y * w + (x + 1)].a > 128) ||
                        (y > 0 && copy[(y - 1) * w + x].a > 128) ||
                        (y < h - 1 && copy[(y + 1) * w + x].a > 128);
                    if (touch) buf[y * w + x] = outlineCol;
                }
            }
        }

        public static void CompositeEyeIntoBodyForPreview(Color32[] body, Color32[] eye, int w, int h)
        {
            for (int i = 0; i < w * h; i++)
            {
                if (eye[i].a > 0) body[i] = eye[i];
            }
        }

        public static void ExportDualAnimationSheets(
            string baseAnimName,
            BossPartsKit kit,
            BossFramePose[] poses,
            out Color32[][] previewCompositedFrames,
            out string logSummary)
        {
            Directory.CreateDirectory(ToAbsolutePath(SheetsDir));
            int count = poses.Length;
            int sheetW = FrameW * count;
            int sheetH = FrameH;

            Color32[] bodySheet = new Color32[sheetW * sheetH];
            Color32[] eyeSheet = new Color32[sheetW * sheetH];
            previewCompositedFrames = new Color32[count][];
            List<string> logs = new List<string>(count);

            for (int f = 0; f < count; f++)
            {
                string metrics = AssembleFrame(kit, poses[f], false, out Color32[] fbBody, out Color32[] fbEye);
                BlitBuffer(fbBody, FrameW, FrameH, bodySheet, f * FrameW, 0, sheetW);
                BlitBuffer(fbEye, FrameW, FrameH, eyeSheet, f * FrameW, 0, sheetW);

                AssembleFrame(kit, poses[f], true, out Color32[] prevBody, out Color32[] prevEye);
                CompositeEyeIntoBodyForPreview(prevBody, prevEye, FrameW, FrameH);
                previewCompositedFrames[f] = prevBody;

                logs.Add($"F{f + 1}({poses[f].Label}):{metrics}");
            }

            string bodyRelPath = $"{SheetsDir}/{baseAnimName}.png";
            string eyeRelPath = $"{SheetsDir}/{baseAnimName}_Eye.png";
            SavePng(bodySheet, sheetW, sheetH, ToAbsolutePath(bodyRelPath));
            SavePng(eyeSheet, sheetW, sheetH, ToAbsolutePath(eyeRelPath));

            ConfigureSlicedSheet(bodyRelPath, baseAnimName, count);
            ConfigureSlicedSheet(eyeRelPath, $"{baseAnimName}_Eye", count);

            logSummary = $"{baseAnimName}({count}f): {string.Join(" | ", logs)}";
        }

        public static void ConfigureSlicedSheet(
            string relPath,
            string prefix,
            int frameCount,
            int cellW = FrameW,
            int cellH = FrameH,
            SpriteAlignment alignment = SpriteAlignment.BottomCenter,
            float pivotX = 0.5f,
            float pivotY = 0f)
        {
            AssetDatabase.ImportAsset(relPath, ImportAssetOptions.ForceUpdate);
            TextureImporter ti = AssetImporter.GetAtPath(relPath) as TextureImporter;
            if (ti == null) return;

            ti.textureType = TextureImporterType.Sprite;
            ti.spriteImportMode = SpriteImportMode.Multiple;
            ti.spritePixelsPerUnit = PixelsPerUnit;
            ti.filterMode = FilterMode.Point;
            ti.textureCompression = TextureImporterCompression.Uncompressed;
            ti.mipmapEnabled = false;
            ti.alphaIsTransparency = true;

            var factories = new SpriteDataProviderFactories();
            factories.Init();
            var dataProvider = factories.GetSpriteEditorDataProviderFromObject(ti);
            dataProvider.InitSpriteEditorDataProvider();

            var existingIds = new Dictionary<string, GUID>();
            var oldRects = dataProvider.GetSpriteRects();
            if (oldRects != null)
            {
                foreach (var r in oldRects)
                {
                    if (!string.IsNullOrEmpty(r.name)) existingIds[r.name] = r.spriteID;
                }
            }

            var rects = new SpriteRect[frameCount];
            for (int i = 0; i < frameCount; i++)
            {
                string sName = $"{prefix}_{i}";
                GUID id = existingIds.TryGetValue(sName, out GUID prevId) ? prevId : GUID.Generate();
                rects[i] = new SpriteRect
                {
                    name = sName,
                    rect = new Rect(i * cellW, 0, cellW, cellH),
                    alignment = alignment,
                    pivot = new Vector2(pivotX, pivotY),
                    spriteID = id
                };
            }

            dataProvider.SetSpriteRects(rects);
            dataProvider.Apply();
            EditorUtility.SetDirty(ti);
            ti.SaveAndReimport();
        }

        public static void SaveLabeledPreviewGrid(
            string previewRelPath,
            string[] rowLabels,
            Color32[][][] rowsFrames,
            int scale = PreviewScale,
            int frameW = FrameW,
            int frameH = FrameH,
            bool drawRefLines = true)
        {
            Directory.CreateDirectory(ToAbsolutePath(PreviewsDir));
            int rowCount = rowsFrames.Length;
            int maxCols = 0;
            for (int r = 0; r < rowCount; r++) maxCols = Mathf.Max(maxCols, rowsFrames[r].Length);

            int cellW = frameW * scale;
            int cellH = frameH * scale;
            int pad = 12;
            int headerH = 28;
            int totalW = pad + maxCols * (cellW + pad);
            int totalH = pad + rowCount * (cellH + headerH + pad);

            Color32[] canvas = new Color32[totalW * totalH];
            Color32 bgA = new Color32(0x16, 0x18, 0x1D, 0xFF);
            Color32 bgB = new Color32(0x1D, 0x20, 0x27, 0xFF);

            for (int y = 0; y < totalH; y++)
            {
                for (int x = 0; x < totalW; x++)
                {
                    bool checker = ((x / 16) + (y / 16)) % 2 == 0;
                    canvas[y * totalW + x] = checker ? bgA : bgB;
                }
            }

            for (int r = 0; r < rowCount; r++)
            {
                int rowTop = totalH - pad - r * (cellH + headerH + pad);
                int cellBottomY = rowTop - headerH - cellH;

                DrawMiniText(canvas, totalW, totalH, pad, rowTop - 16, rowLabels[r], new Color32(0xF0, 0xC8, 0x5A, 0xFF), 2);

                int cols = rowsFrames[r].Length;
                for (int c = 0; c < cols; c++)
                {
                    int cellX = pad + c * (cellW + pad);
                    DrawRectOutline(canvas, totalW, totalH, cellX, cellBottomY, cellW, cellH, new Color32(0x36, 0x3D, 0x4A, 0xFF));
                    if (drawRefLines)
                    {
                        int groundScreenY = cellBottomY + 2 * scale;
                        DrawHLineRaw(canvas, totalW, totalH, cellX, cellX + cellW - 1, groundScreenY, new Color32(0x45, 0x7A, 0x58, 0xFF));
                        int enemyRefY = groundScreenY + 55 * scale;
                        if (enemyRefY < cellBottomY + cellH)
                        {
                            DrawHLineRaw(canvas, totalW, totalH, cellX + 4, cellX + 18, enemyRefY, new Color32(0x5A, 0x90, 0xC8, 0xFF));
                        }
                    }

                    Color32[] src = rowsFrames[r][c];
                    for (int sy = 0; sy < frameH; sy++)
                    {
                        for (int sx = 0; sx < frameW; sx++)
                        {
                            Color32 px = src[sy * frameW + sx];
                            if (px.a == 0) continue;
                            for (int oy = 0; oy < scale; oy++)
                            {
                                for (int ox = 0; ox < scale; ox++)
                                {
                                    int dx = cellX + sx * scale + ox;
                                    int dy = cellBottomY + sy * scale + oy;
                                    if (dx >= 0 && dx < totalW && dy >= 0 && dy < totalH)
                                    {
                                        canvas[dy * totalW + dx] = px;
                                    }
                                }
                            }
                        }
                    }
                }
            }

            SavePng(canvas, totalW, totalH, ToAbsolutePath(previewRelPath));
        }

        private static PartSprite ClonePart(PartSprite src)
        {
            return new PartSprite
            {
                W = src.W,
                H = src.H,
                Pivot = src.Pivot,
                Pixels = (Color32[])src.Pixels.Clone()
            };
        }

        private static void RemapEyePreviewColors(Color32[] pixels, bool dim)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0) continue;
                bool isCore = pixels[i].r > 235;
                Color32 c = isCore ? ColEyePreviewCore : ColEyePreviewRim;
                if (dim) c = new Color32((byte)(c.r / 3), (byte)(c.g / 3), (byte)(c.b / 3), c.a);
                pixels[i] = c;
            }
        }

        private static void DimEyePixels(Color32[] pixels, float factor)
        {
            for (int i = 0; i < pixels.Length; i++)
            {
                if (pixels[i].a == 0) continue;
                pixels[i] = new Color32(
                    (byte)Mathf.RoundToInt(pixels[i].r * factor),
                    (byte)Mathf.RoundToInt(pixels[i].g * factor),
                    (byte)Mathf.RoundToInt(pixels[i].b * factor),
                    pixels[i].a);
            }
        }

        private static Vector2 RotateOffset(Vector2 v, float degCCW)
        {
            float r = degCCW * Mathf.Deg2Rad;
            float c = Mathf.Cos(r);
            float s = Mathf.Sin(r);
            return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c);
        }

        private static void SetPx(PartSprite p, int x, int y, Color32 col)
        {
            if (x >= 0 && x < p.W && y >= 0 && y < p.H) p.Pixels[y * p.W + x] = col;
        }

        private static void DrawHLine(PartSprite p, int x0, int x1, int y, Color32 col)
        {
            if (y < 0 || y >= p.H) return;
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(p.W - 1, x1); x++) p.Pixels[y * p.W + x] = col;
        }

        private static void DrawVLine(PartSprite p, int x, int y0, int y1, Color32 col)
        {
            if (x < 0 || x >= p.W) return;
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(p.H - 1, y1); y++) p.Pixels[y * p.W + x] = col;
        }

        private static void FillRect(PartSprite p, int x0, int y0, int x1, int y1, Color32 col)
        {
            for (int y = Mathf.Max(0, y0); y <= Mathf.Min(p.H - 1, y1); y++)
                for (int x = Mathf.Max(0, x0); x <= Mathf.Min(p.W - 1, x1); x++)
                    p.Pixels[y * p.W + x] = col;
        }

        private static void FillBevelBox(PartSprite p, int x0, int y0, int x1, int y1, Color32 dark, Color32 baseCol, Color32 hi)
        {
            FillRect(p, x0, y0, x1, y1, baseCol);
            DrawHLine(p, x0, x1, y1, hi);
            DrawVLine(p, x1, y0, y1, hi);
            DrawHLine(p, x0, x1, y0, dark);
            DrawVLine(p, x0, y0, y1, dark);
        }

        private static void DrawThickLine(PartSprite p, int x0, int y0, int x1, int y1, int radius, Color32 col)
        {
            int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0)) * 2 + 1;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps;
                int cx = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
                int cy = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
                for (int oy = -radius; oy <= radius; oy++)
                    for (int ox = -radius; ox <= radius; ox++)
                        if (ox * ox + oy * oy <= radius * radius) SetPx(p, cx + ox, cy + oy, col);
            }
        }

        public static void AlphaBlendPixel(ref Color32 dst, Color32 src)
        {
            float sa = src.a / 255f;
            float da = dst.a / 255f;
            float oa = sa + da * (1f - sa);
            if (oa <= 0.001f) { dst = default; return; }
            byte r = (byte)Mathf.RoundToInt((src.r * sa + dst.r * da * (1f - sa)) / oa);
            byte g = (byte)Mathf.RoundToInt((src.g * sa + dst.g * da * (1f - sa)) / oa);
            byte b = (byte)Mathf.RoundToInt((src.b * sa + dst.b * da * (1f - sa)) / oa);
            dst = new Color32(r, g, b, (byte)Mathf.RoundToInt(oa * 255f));
        }

        private static int FindMinOpaqueY(Color32[] buf, int w, int h)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (buf[y * w + x].a > 0) return y;
            return int.MaxValue;
        }

        private static void ShiftBufferY(Color32[] buf, int w, int h, int dy)
        {
            if (dy == 0) return;
            Color32[] copy = (Color32[])buf.Clone();
            Array.Clear(buf, 0, buf.Length);
            for (int y = 0; y < h; y++)
            {
                int ny = y + dy;
                if (ny < 0 || ny >= h) continue;
                Array.Copy(copy, y * w, buf, ny * w, w);
            }
        }

        private static void ComputeBounds(Color32[] buf, int w, int h, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = w; maxX = -1; minY = h; maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (buf[y * w + x].a > 0)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
        }

        public static void BlitBuffer(Color32[] src, int sw, int sh, Color32[] dst, int dstX, int dstY, int dw)
        {
            for (int y = 0; y < sh; y++)
                Array.Copy(src, y * sw, dst, (dstY + y) * dw + dstX, sw);
        }

        public static void SavePartPng(PartSprite part, string relPath)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ToAbsolutePath(relPath)) ?? string.Empty);
            SavePng(part.Pixels, part.W, part.H, ToAbsolutePath(relPath));
        }

        public static void SavePng(Color32[] pixels, int w, int h, string absPath)
        {
            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.SetPixels32(pixels);
            tex.Apply();
            byte[] bytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string tmpPath = absPath + ".tmp";
            File.WriteAllBytes(tmpPath, bytes);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (File.Exists(absPath)) File.Delete(absPath);
                    File.Move(tmpPath, absPath);
                    return;
                }
                catch (IOException) when (attempt < 4)
                {
                    System.GC.Collect();
                    System.GC.WaitForPendingFinalizers();
                    System.Threading.Thread.Sleep(40);
                }
            }
            if (File.Exists(tmpPath)) File.Delete(tmpPath);
            File.WriteAllBytes(absPath, bytes);
        }

        public static string ToAbsolutePath(string relPath)
        {
            string projRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.Combine(projRoot, relPath.Replace('/', Path.DirectorySeparatorChar));
        }

        private static void DrawHLineRaw(Color32[] c, int w, int h, int x0, int x1, int y, Color32 col)
        {
            if (y < 0 || y >= h) return;
            for (int x = Mathf.Max(0, x0); x <= Mathf.Min(w - 1, x1); x++) c[y * w + x] = col;
        }

        private static void DrawRectOutline(Color32[] c, int w, int h, int x, int y, int rw, int rh, Color32 col)
        {
            DrawHLineRaw(c, w, h, x, x + rw - 1, y, col);
            DrawHLineRaw(c, w, h, x, x + rw - 1, y + rh - 1, col);
            for (int iy = Mathf.Max(0, y); iy < Mathf.Min(h, y + rh); iy++)
            {
                if (x >= 0 && x < w) c[iy * w + x] = col;
                if (x + rw - 1 >= 0 && x + rw - 1 < w) c[iy * w + x + rw - 1] = col;
            }
        }

        private static void DrawMiniText(Color32[] c, int w, int h, int startX, int startY, string text, Color32 col, int scale)
        {
            if (string.IsNullOrEmpty(text)) return;
            string up = text.ToUpperInvariant();
            int cursor = startX;
            foreach (char ch in up)
            {
                ushort mask = GetGlyph3x5(ch);
                for (int r = 0; r < 5; r++)
                {
                    for (int colIdx = 0; colIdx < 3; colIdx++)
                    {
                        int bit = r * 3 + (2 - colIdx);
                        if (((mask >> bit) & 1) == 0) continue;
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = cursor + colIdx * scale + sx;
                                int py = startY + r * scale + sy;
                                if (px >= 0 && px < w && py >= 0 && py < h) c[py * w + px] = col;
                            }
                    }
                }
                cursor += 4 * scale;
            }
        }

        private static ushort GetGlyph3x5(char ch)
        {
            switch (ch)
            {
                case 'A': return 0b010_101_111_101_101;
                case 'B': return 0b110_101_110_101_110;
                case 'C': return 0b011_100_100_100_011;
                case 'D': return 0b110_101_101_101_110;
                case 'E': return 0b111_100_110_100_111;
                case 'F': return 0b111_100_110_100_100;
                case 'G': return 0b011_100_101_101_011;
                case 'H': return 0b101_101_111_101_101;
                case 'I': return 0b111_010_010_010_111;
                case 'J': return 0b001_001_001_101_010;
                case 'K': return 0b101_101_110_101_101;
                case 'L': return 0b100_100_100_100_111;
                case 'M': return 0b101_111_111_101_101;
                case 'N': return 0b101_111_111_111_101;
                case 'O': return 0b010_101_101_101_010;
                case 'P': return 0b110_101_110_100_100;
                case 'Q': return 0b010_101_101_111_011;
                case 'R': return 0b110_101_110_101_101;
                case 'S': return 0b011_100_010_001_110;
                case 'T': return 0b111_010_010_010_010;
                case 'U': return 0b101_101_101_101_111;
                case 'V': return 0b101_101_101_101_010;
                case 'W': return 0b101_101_111_111_101;
                case 'X': return 0b101_101_010_101_101;
                case 'Y': return 0b101_101_010_010_010;
                case 'Z': return 0b111_001_010_100_111;
                case '0': return 0b111_101_101_101_111;
                case '1': return 0b010_110_010_010_111;
                case '2': return 0b110_001_010_100_111;
                case '3': return 0b110_001_110_001_110;
                case '4': return 0b101_101_111_001_001;
                case '5': return 0b111_100_110_001_110;
                case '6': return 0b011_100_111_101_111;
                case '7': return 0b111_001_010_010_010;
                case '8': return 0b111_101_111_101_111;
                case '9': return 0b111_101_111_001_110;
                case '-': return 0b000_000_111_000_000;
                case '+': return 0b000_010_111_010_000;
                case '/': return 0b001_001_010_100_100;
                case ':': return 0b000_010_000_010_000;
                case '(': return 0b010_100_100_100_010;
                case ')': return 0b010_001_001_001_010;
                case '_': return 0b000_000_000_000_111;
                default: return 0;
            }
        }
    }
}
#endif
