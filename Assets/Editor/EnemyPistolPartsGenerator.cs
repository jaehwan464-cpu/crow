using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 12-Part & 2-Frame Idle Generator for Enemy_Pistol (Slum Pistol Enemy).
    /// Matches the uploaded reference (navy cap with forward visor + burgundy lower-face mask + brown crossbody sling/pouch
    /// over dark slate-navy zip jacket + olive-charcoal cargo pants + brown work boots + silver-slide pistol).
    /// Outputs strictly isolated 0-deg 64x64 PNG parts to Assets/Sprites/Enemies/Pistol/Parts/,
    /// Enemy_Pistol_Idle.png (128x64) to Assets/Sprites/Enemies/Pistol/Sheets/,
    /// and a 4x preview sheet preview_pistol_parts_and_idle_v1.png.
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyPistolPartsGenerator
    {
        private const int FrameSize = 64;
        private const int IdleFrameCount = 2;
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Pistol/Parts";
        private const string IdleSheetRelPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Idle.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Pistol/preview_pistol_parts_and_idle_v2.png";

        // Exact part-local pivots aligned to Enemy_Knife proportions (shared with future animation bakers)
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.8f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(34.5f, 37.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 PistolLocalGrip = new Vector2(28.5f, 38.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        // Locked Slum Pistol Enemy 3/4 Palette
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);      // #141215

        // Head: Dark navy-slate baseball cap + forward visor + eye/brow slit + burgundy bandana mask
        private static readonly Color32 ColCapDark = new Color32(0x18, 0x1E, 0x29, 0xFF);      // #181E29
        private static readonly Color32 ColCapBase = new Color32(0x25, 0x2E, 0x3D, 0xFF);      // #252E3D
        private static readonly Color32 ColCapHi = new Color32(0x38, 0x45, 0x5B, 0xFF);        // #38455B
        private static readonly Color32 ColBandanaDark = new Color32(0x3D, 0x16, 0x1A, 0xFF);  // #3D161A
        private static readonly Color32 ColBandanaBase = new Color32(0x5E, 0x23, 0x28, 0xFF);  // #5E2328
        private static readonly Color32 ColBandanaHi = new Color32(0x7A, 0x2E, 0x35, 0xFF);    // #7A2E35
        private static readonly Color32 ColSkinBase = new Color32(0xD9, 0xA0, 0x77, 0xFF);     // #D9A077
        private static readonly Color32 ColSkinShadow = new Color32(0xB0, 0x7A, 0x54, 0xFF);   // #B07A54
        private static readonly Color32 ColSkinHi = new Color32(0xEB, 0xB8, 0x92, 0xFF);
        private static readonly Color32 ColEyeWhite = new Color32(0xE8, 0xE6, 0xEE, 0xFF);

        // Torso: Dark slate-navy zip jacket + brown leather crossbody sling strap + brass pouch clasp
        private static readonly Color32 ColJacketDark = new Color32(0x18, 0x1F, 0x2A, 0xFF);   // #181F2A
        private static readonly Color32 ColJacketBase = new Color32(0x25, 0x2F, 0x3F, 0xFF);   // #252F3F
        private static readonly Color32 ColJacketHi = new Color32(0x36, 0x44, 0x59, 0xFF);     // #364459
        private static readonly Color32 ColSlingDark = new Color32(0x3E, 0x2A, 0x1C, 0xFF);    // #3E2A1C
        private static readonly Color32 ColSlingBase = new Color32(0x5C, 0x40, 0x2B, 0xFF);    // #5C402B
        private static readonly Color32 ColSlingHi = new Color32(0x7B, 0x56, 0x3B, 0xFF);      // #7B563B
        private static readonly Color32 ColBrassClasp = new Color32(0xD4, 0xA8, 0x57, 0xFF);   // #D4A857

        // Arms: dark slate-navy rolled sleeve + bare forearm skin + full dark tactical glove
        private static readonly Color32 ColSleeveDark = new Color32(0x16, 0x1C, 0x26, 0xFF);
        private static readonly Color32 ColSleeveBase = new Color32(0x25, 0x2F, 0x3F, 0xFF);
        private static readonly Color32 ColSleeveHi = new Color32(0x36, 0x44, 0x59, 0xFF);
        private static readonly Color32 ColGloveBase = new Color32(0x27, 0x2B, 0x33, 0xFF);    // #272B33
        private static readonly Color32 ColGloveDark = new Color32(0x1B, 0x1E, 0x24, 0xFF);

        // Legs: olive-charcoal cargo pants + rugged brown slum boots
        private static readonly Color32 ColPantsFrontSh = new Color32(0x27, 0x26, 0x20, 0xFF); // #272620
        private static readonly Color32 ColPantsFront = new Color32(0x3A, 0x39, 0x31, 0xFF);   // #3A3931
        private static readonly Color32 ColPantsFrontHi = new Color32(0x4D, 0x4B, 0x40, 0xFF); // #4D4B40
        private static readonly Color32 ColPantsBackSh = new Color32(0x1B, 0x1A, 0x16, 0xFF);
        private static readonly Color32 ColPantsBack = new Color32(0x26, 0x25, 0x20, 0xFF);
        private static readonly Color32 ColBootUpper = new Color32(0x52, 0x40, 0x33, 0xFF);    // #524033
        private static readonly Color32 ColBootUpperBack = new Color32(0x3D, 0x2F, 0x25, 0xFF);
        private static readonly Color32 ColBootHi = new Color32(0x69, 0x53, 0x43, 0xFF);
        private static readonly Color32 ColBootSole = new Color32(0x22, 0x1C, 0x18, 0xFF);     // #221C18

        // Weapon: Compact semi-auto pistol (matte dark frame/grip + brushed silver-steel slide)
        private static readonly Color32 ColGunGrip = new Color32(0x24, 0x28, 0x30, 0xFF);      // #242830
        private static readonly Color32 ColGunFrame = new Color32(0x3B, 0x44, 0x54, 0xFF);     // #3B4454
        private static readonly Color32 ColGunSlide = new Color32(0x94, 0xA3, 0xB8, 0xFF);     // #94A3B8
        private static readonly Color32 ColGunSlideHi = new Color32(0xCB, 0xD5, 0xE1, 0xFF);   // #CBD5E1

        private struct PartSpec
        {
            public string FileName;
            public string ShortLabel;
        }

        private enum PartFilter
        {
            None,
            StripOutline
        }

        [MenuItem("Crow/Sprites/Generate Enemy Pistol 12 Parts & Idle")]
        public static void GenerateAll()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Directory.CreateDirectory(absPartsDir);

            PartSpec[] specs =
            {
                BuildHead(absPartsDir),
                BuildTorso(absPartsDir),
                BuildPelvis(absPartsDir),
                BuildArmUpper(absPartsDir, "04_Arm_R_Upper.png", "04", true),
                BuildArmLower(absPartsDir, "05_Arm_R_Lower.png", "05", true),
                BuildArmUpper(absPartsDir, "06_Arm_L_Upper.png", "06", false),
                BuildArmLower(absPartsDir, "07_Arm_L_Lower.png", "07", false),
                BuildPistol(absPartsDir),
                BuildLegThigh(absPartsDir, "09_Leg_Front_Thigh.png", "09", true),
                BuildLegCalf(absPartsDir, "10_Leg_Front_Calf.png", "10", true),
                BuildLegThigh(absPartsDir, "11_Leg_Back_Thigh.png", "11", false),
                BuildLegCalf(absPartsDir, "12_Leg_Back_Calf.png", "12", false),
            };

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            foreach (PartSpec s in specs)
            {
                ConfigurePartImporter($"{PartsRelDir}/{s.FileName}");
            }

            Texture2D[] diskParts = new Texture2D[specs.Length];
            for (int i = 0; i < specs.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, specs[i].FileName));
            }

            string f1Metrics = AssembleIdleFrame(diskParts, false, out Color32[] idleFrame1);
            string f2Metrics = AssembleIdleFrame(diskParts, true, out Color32[] idleFrame2);

            Color32[] idleSheet = new Color32[(FrameSize * IdleFrameCount) * FrameSize];
            BlitFrame(idleFrame1, idleSheet, 0, FrameSize * IdleFrameCount);
            BlitFrame(idleFrame2, idleSheet, FrameSize, FrameSize * IdleFrameCount);

            SavePng(idleSheet, FrameSize * IdleFrameCount, FrameSize, ToAbsolutePath(IdleSheetRelPath));
            AssetDatabase.ImportAsset(IdleSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureIdleSheetImporter(IdleSheetRelPath);

            BuildPreviewSheet(idleFrame1, idleFrame2, diskParts, specs);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyPistolPartsGenerator] Generated 12 vertical 64x64 parts + Idle sheet -> {IdleSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"F1(Stand): {f1Metrics}\nF2(Breath): {f2Metrics} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        // =====================================================================
        // 01_Head: Navy Baseball Cap (forward visor) + Eye Slit + Burgundy Mask
        // Proportioned to match Enemy_Knife head scale (~12x13)
        // =====================================================================
        private static PartSpec BuildHead(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Compact head matching Enemy_Knife head height (interior y=29..39 -> with outline y=28..40, 13px tall)
            for (int y = 29; y <= 39; y++)
            {
                int xLo = 28;
                int xHi = 35;

                if (y == 39) { xLo = 30; xHi = 33; }
                else if (y == 38) { xLo = 29; xHi = 34; }
                else if (y >= 35) { xLo = 28; xHi = 35; }
                else if (y >= 32) { xLo = 28; xHi = 35; }
                else if (y == 31) { xLo = 29; xHi = 35; }
                else if (y == 30) { xLo = 29; xHi = 34; }
                else if (y == 29) { xLo = 30; xHi = 33; }

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;

                    if (y >= 35)
                    {
                        // Navy baseball cap crown
                        if (y >= 37 && x >= 31 && x <= 34)
                            cols[x, y] = ColCapHi;
                        else if (x <= 28 || (y == 35 && x <= 30))
                            cols[x, y] = ColCapDark;
                        else
                            cols[x, y] = ColCapBase;
                    }
                    else if (y >= 31)
                    {
                        // Exposed face & eye under cap visor
                        if (x == 28 && y >= 33)
                            cols[x, y] = ColCapDark;
                        else if (x <= 29)
                            cols[x, y] = ColSkinShadow;
                        else if (y == 34)
                            cols[x, y] = ColSkinShadow; // Visor cast shadow on brow
                        else if (y == 33)
                            cols[x, y] = (x == 31 || x == 32 || x == 35) ? ColSkinShadow : ColSkinBase;
                        else if (y == 32)
                        {
                            if (x == 32 || x == 35) cols[x, y] = ColOutline;
                            else if (x == 31) cols[x, y] = ColEyeWhite;
                            else if (x == 34) cols[x, y] = ColSkinHi;
                            else cols[x, y] = ColSkinBase;
                        }
                        else
                        {
                            cols[x, y] = (x == 35) ? ColSkinShadow : ((x == 33 || x == 34) ? ColSkinHi : ColSkinBase);
                        }
                    }
                    else
                    {
                        // Burgundy lower-face mask (triangular jaw contour)
                        bool inMask = (y == 30 && x >= 30) || (y == 29 && x >= 30);
                        if (!inMask)
                            cols[x, y] = ColBandanaDark;
                        else if (y == 30 && x >= 33)
                            cols[x, y] = ColBandanaHi;
                        else if (x == 30 || y == 29)
                            cols[x, y] = (x >= 32 && y == 29) ? ColBandanaBase : ColBandanaDark;
                        else
                            cols[x, y] = ColBandanaBase;
                    }
                }
            }

            // Forward projecting baseball cap visor/brim (+X right at y=35..36, x=35..37)
            mask[36, 35] = true; cols[36, 35] = ColCapHi;
            mask[37, 35] = true; cols[37, 35] = ColCapBase;
            mask[36, 36] = true; cols[36, 36] = ColCapBase;
            cols[35, 35] = ColCapHi;
            cols[34, 35] = ColCapHi;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "01_Head.png"));
            return new PartSpec { FileName = "01_Head.png", ShortLabel = "01" };
        }

        // =====================================================================
        // 02_Torso: Slim Athletic Navy Zip Jacket + Crossbody Brown Sling Strap & Round Pouch (11x20)
        // =====================================================================
        private static PartSpec BuildTorso(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Slimmer waist (y=24..25: x=29..34 -> 8px outline) tapering up to chest (y=31..36: x=27..35 -> 11px outline)
            for (int y = 24; y <= 39; y++)
            {
                int xLo = y <= 25 ? 29 : (y <= 30 ? 28 : (y <= 36 ? 27 : (y == 37 ? 28 : 29)));
                int xHi = y <= 25 ? 34 : (y <= 36 ? 35 : (y == 37 ? 35 : (y == 38 ? 34 : 33)));

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;

                    if (y == 24 || x == xLo)
                        cols[x, y] = ColJacketDark;
                    else if (x == 33 && y <= 38)
                        cols[x, y] = ColOutline; // Front zipper track
                    else if (x >= 34 || (y >= 35 && x >= 30 && x <= 32))
                        cols[x, y] = ColJacketHi;
                    else
                        cols[x, y] = ColJacketBase;
                }
            }

            // Jacket stand collar (y=40..41, slimmed to x=29..33)
            for (int x = 29; x <= 33; x++)
            {
                mask[x, 40] = true;
                cols[x, 40] = (x >= 31) ? ColJacketHi : ColJacketDark;
            }
            mask[29, 41] = true; cols[29, 41] = ColJacketHi;
            mask[30, 41] = true; cols[30, 41] = ColJacketBase;

            // Diagonal brown leather crossbody sling strap (x=34..28 across slim chest)
            for (int t = 0; t <= 12; t++)
            {
                int sx = 34 - Mathf.RoundToInt(t * 0.52f); // 34 down to 28
                int sy = 38 - t;                           // 38 down to 26
                if (sx >= 27 && sx <= 35 && sy >= 24 && sy <= 39 && mask[sx, sy])
                {
                    cols[sx, sy] = ColSlingBase;
                    if (sx - 1 >= 27 && mask[sx - 1, sy]) cols[sx - 1, sy] = ColSlingDark;
                    if (sx + 1 <= 35 && t >= 2 && t <= 10 && mask[sx + 1, sy]) cols[sx + 1, sy] = ColSlingHi;
                }
            }

            // Round brown chest pouch + bright brass clasp (x=30..32, y=31..33)
            for (int y = 31; y <= 33; y++)
            {
                for (int x = 30; x <= 32; x++)
                {
                    if ((x == 30 || x == 32) && (y == 31 || y == 33)) continue;
                    cols[x, y] = (x == 31 && y == 32) ? ColBrassClasp : (y == 33 ? ColSlingHi : ColSlingBase);
                }
            }
            cols[30, 32] = ColSlingDark;
            cols[31, 31] = ColSlingDark;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "02_Torso.png"));
            return new PartSpec { FileName = "02_Torso.png", ShortLabel = "02" };
        }

        // =====================================================================
        // 03_Pelvis: Slim Tapered Cargo Hip + Dark Leather Belt (Flush under 8px waist)
        // =====================================================================
        private static PartSpec BuildPelvis(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Belt row matching slimmed jacket waist x=29..34 (8px with outline)
            for (int x = 29; x <= 34; x++)
            {
                mask[x, 34] = true;
                cols[x, 34] = (x == 31 || x == 32) ? ColSlingHi : ColBootSole;
            }
            // Slim downward hip taper: y=32..33 (29..34), y=31 (29..33)
            for (int y = 31; y <= 33; y++)
            {
                int xLo = 29;
                int xHi = (y >= 32) ? 34 : 33;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (x <= 30 && y <= 32) cols[x, y] = ColPantsFrontSh;
                    else if (x >= 33) cols[x, y] = ColPantsFrontHi;
                    else cols[x, y] = ColPantsFront;
                }
            }
            for (int x = 30; x <= 32; x++)
            {
                mask[x, 30] = true;
                cols[x, 30] = ColPantsFrontSh;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "03_Pelvis.png"));
            return new PartSpec { FileName = "03_Pelvis.png", ShortLabel = "03" };
        }

        // =====================================================================
        // 04 & 06) Upper Arm: Navy Jacket Rolled Sleeve (y=30..37 -> 5x10 matching Knife)
        // =====================================================================
        private static PartSpec BuildArmUpper(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            for (int y = 30; y <= 37; y++)
            {
                int xLo = y >= 35 ? 30 : 31;
                int xHi = 32;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = (x == xHi) ? ColSleeveHi : ColSleeveBase;
                    else
                        cols[x, y] = (x == xHi) ? ColSleeveBase : ColSleeveDark;
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 05 & 07) Lower Arm: Navy Cuff + Bare Forearm Skin + Full Dark Tactical Glove (y=29..37 -> 4x11 matching Knife)
        // =====================================================================
        private static PartSpec BuildArmLower(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            for (int y = 29; y <= 37; y++)
            {
                for (int x = 31; x <= 32; x++)
                {
                    mask[x, y] = true;

                    if (y >= 34)
                    {
                        cols[x, y] = isFront ? (x == 32 ? ColSleeveHi : ColSleeveBase) : (x == 32 ? ColSleeveBase : ColSleeveDark);
                    }
                    else if (y >= 31)
                    {
                        cols[x, y] = isFront ? (x == 32 ? ColSkinHi : ColSkinBase) : (x == 32 ? ColSkinBase : ColSkinShadow);
                    }
                    else
                    {
                        // Full dark tactical glove fist (y=29..30)
                        cols[x, y] = isFront ? (x == 32 ? ColGloveBase : ColGloveDark) : ColGloveDark;
                    }
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 08_Pistol: Compact Vertical 0-deg Downward Semi-Auto Pistol (Crisp L-Silhouette)
        // Slide on +X, Lower Frame & Trigger Guard & Angled Grip protruding -X
        // Rotated +90 deg CCW -> Silver Slide sits cleanly TOP (+Y), Barrel points +X, Grip hangs BELOW (-Y)
        // =====================================================================
        private static PartSpec BuildPistol(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // 1. Compact handgun barrel & silver slide (interior y=32..40, 9px -> crisp stepped muzzle at y=32)
            // Short enough to unmistakably read as a pistol rather than a blade when hanging at the hip
            for (int y = 33; y <= 40; y++)
            {
                mask[31, y] = true;
                mask[32, y] = true;
                cols[31, y] = ColGunFrame; // Dark gunmetal lower receiver / rail (#3B4454)
                cols[32, y] = (y == 33 || y == 37 || y >= 39) ? ColGunSlideHi : ColGunSlide; // Silver top slide (#CBD5E1 / #94A3B8)
            }
            // Stepped silver muzzle front-sight tip extending 1px cleanly past lower dustcover
            mask[32, 32] = true;
            cols[32, 32] = ColGunSlideHi;

            // 2. Crisp trigger guard stud at (30, 36) leaving (28..30, 32..35) completely open
            mask[30, 36] = true;
            cols[30, 36] = ColGunFrame;

            // 3. Pronounced backward-angled grip handle on -X side (y=38..41, x=27..30)
            for (int x = 28; x <= 30; x++) { mask[x, 38] = true; cols[x, 38] = ColGunGrip; }
            for (int x = 27; x <= 30; x++) { mask[x, 39] = true; cols[x, 39] = (x == 29) ? ColGunFrame : ColGunGrip; }
            for (int x = 27; x <= 29; x++) { mask[x, 40] = true; cols[x, 40] = ColGunGrip; }
            for (int x = 27; x <= 28; x++) { mask[x, 41] = true; cols[x, 41] = ColGunFrame; } // Magazine floorplate lip

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "08_Pistol.png"));
            return new PartSpec { FileName = "08_Pistol.png", ShortLabel = "08" };
        }

        // =====================================================================
        // 09 & 11) Thighs: Slim Athletic Olive-Charcoal Cargo Pants (Rounded hip pivot so swinging never bulges back)
        // =====================================================================
        private static PartSpec BuildLegThigh(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // y=27..38 interior -> sleek 3px column (x=30..32), rounded hip cap at y=38 (x=31) around ThighLocalHip (31.0, 36.5)
            for (int y = 27; y <= 38; y++)
            {
                int xLo = (y == 38) ? 31 : 30;
                int xHi = (y == 38) ? 31 : 32;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = (x == xHi) ? ColPantsFrontHi : ColPantsFront;
                    else
                        cols[x, y] = (x == xHi) ? ColPantsBack : ColPantsBackSh;
                }
            }

            if (isFront)
            {
                // Subtle cargo pocket fold within slim silhouette (no 4px hip bulge)
                cols[32, 32] = ColPantsFrontSh;
                cols[32, 33] = ColPantsFrontHi;
                cols[31, 32] = ColPantsFrontHi;
                cols[31, 31] = ColPantsFrontSh;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 10 & 12) Calves + Rugged Brown Work Boots (8x17 matching Knife)
        // =====================================================================
        private static PartSpec BuildLegCalf(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Vertical calf y=30..41 (12 interior rows)
            for (int y = 30; y <= 41; y++)
            {
                for (int x = 30; x <= 32; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = (x == 32) ? ColPantsFrontHi : ColPantsFront;
                    else
                        cols[x, y] = (x == 32) ? ColPantsBack : ColPantsBackSh;
                }
            }

            // Subtle knee fold & hem crease
            if (isFront)
            {
                cols[32, 38] = ColPantsFrontHi;
                cols[31, 38] = ColPantsFrontSh;
                cols[30, 38] = ColPantsFrontSh;
            }

            // Brown slum work boots: x=30..35, y=27..30 -> bottom outline y=26, total y=26..42 (8x17)
            for (int y = 27; y <= 30; y++)
            {
                int xLo = 30;
                int xHi = y <= 28 ? 35 : (y == 29 ? 34 : 32);
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (y == 27)
                        cols[x, y] = ColBootSole;
                    else
                        cols[x, y] = isFront ? ColBootUpper : ColBootUpperBack;
                }
            }
            if (isFront)
            {
                cols[34, 28] = ColBootHi;
                cols[33, 29] = ColBootHi;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // Standing Idle Assembly (Matched 1:1 to Enemy_Knife proportions: Crown = 54px, Wide A-Stance, Ground = Y=0)
        // =====================================================================
        private static string AssembleIdleFrame(Texture2D[] parts, bool isBreathDown, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];
            float breathY = isBreathDown ? -1.0f : 0.0f;

            Vector2 pelvisWorld = new Vector2(31.0f, 26.5f);
            float torsoPitchDeg = isBreathDown ? 1.5f : 0.0f;
            float torsoCCWDeg = -torsoPitchDeg;

            Vector2 waistWorld = pelvisWorld + new Vector2(0f, 0.5f);
            Vector2 torsoPos = waistWorld + new Vector2(0f, breathY);
            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // Back leg (wide Knife-style A-stance rear leg, tucked cleanly inside slim pelvis)
            Vector2 backHipWorld = pelvisWorld + new Vector2(-1.6f, -2.0f);
            float backThighDeg = -22f;
            float backCalfDeg = -6f;
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, backThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, backThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, backCalfDeg);

            // Back arm (Left arm descending naturally down along forward +X hip flank)
            float leftUpperDeg = isBreathDown ? 4f : 2f;
            float leftLowerDeg = isBreathDown ? 9f : 7f;
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, leftUpperDeg);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, leftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, leftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, 0f);

            // Front leg (wide Knife-style A-stance front leg)
            Vector2 frontHipWorld = pelvisWorld + new Vector2(1.8f, -2.0f);
            float frontThighDeg = 18f;
            float frontCalfDeg = 2f;
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, frontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, frontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, frontCalfDeg);

            // Torso
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // Head (strictly 0-deg unrotated)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // Right arm resting naturally along hip/thigh so compact L-shaped pistol reads cleanly at hip height
            float rightUpperDeg = isBreathDown ? 1f : 3f;
            float rightLowerDeg = isBreathDown ? 19f : 15f;
            float pistolDeg = isBreathDown ? 32f : 28f;

            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, rightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, rightLowerDeg);
            BlitRotatedPart(parts[7], buf, PistolLocalGrip, rightHandWorld, pistolDeg);

            // Front arm draws over the grip handle while leaving rear slide, trigger guard, and full barrel clear
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, rightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, rightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);

            // Ground lowest boot sole pixel strictly to Y = 0
            int minY = GetMinOpaqueY(buf);
            if (minY < FrameSize && minY != 0)
            {
                ShiftBufferY(buf, -minY);
            }

            MeasureBounds(buf, out int minX, out int maxX, out minY, out int maxY);
            outFrame = buf;
            return $"X=[{minX}..{maxX}] Y=[{minY}..{maxY}] W={maxX - minX + 1} H={maxY - minY + 1}";
        }

        // =====================================================================
        // Pixel Assembly & Outline Helpers
        // =====================================================================
        private static Color32[] CommitMaskTo64(bool[,] mask, Color32[,] cols, Color32 outlineCol)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (mask[x, y])
                    {
                        Color32 c = cols[x, y];
                        c.a = 255;
                        buf[y * FrameSize + x] = c;
                        continue;
                    }

                    bool touchesMask = false;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < FrameSize && ny >= 0 && ny < FrameSize && mask[nx, ny])
                        {
                            touchesMask = true;
                            break;
                        }
                    }

                    if (touchesMask)
                    {
                        buf[y * FrameSize + x] = outlineCol;
                    }
                }
            }

            return buf;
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
        // Importers & Preview Sheet
        // =====================================================================
        private static void ConfigurePartImporter(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 64f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.npotScale = TextureImporterNPOTScale.None;
            importer.SaveAndReimport();
        }

        private static void ConfigureIdleSheetImporter(string assetPath)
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

            SpriteMetaData[] metas = new SpriteMetaData[IdleFrameCount];
            for (int i = 0; i < IdleFrameCount; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = $"Enemy_Pistol_Idle_{i}",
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

        private static void BuildPreviewSheet(Color32[] idle1, Color32[] idle2, Texture2D[] parts, PartSpec[] specs)
        {
            const int partTilePx = 128;
            int pw = partTilePx * specs.Length; // 1536
            int ph = 512;
            Color32[] preview = new Color32[pw * ph];

            Color32 bgA = new Color32(34, 37, 44, 255);
            Color32 bgB = new Color32(42, 46, 54, 255);
            Color32 dividerCol = new Color32(95, 102, 118, 255);
            Color32 groundCol = new Color32(46, 224, 112, 255);
            Color32 crownCol = new Color32(236, 126, 118, 255);
            Color32 labelCol = new Color32(248, 248, 250, 255);
            Color32 partLabelCol = new Color32(236, 200, 116, 255);

            for (int y = 0; y < ph; y++)
            {
                int cy = y / 16;
                for (int x = 0; x < pw; x++)
                {
                    int cx = x / 16;
                    preview[y * pw + x] = ((cx + cy) & 1) == 0 ? bgA : bgB;
                }
            }

            // Top Row (Y=256..511): F1 IDLE & F2 BREATH at 4x scale
            int topCellW = FrameSize * PreviewScale; // 256
            Color32[][] idles = { idle1, idle2 };
            string[] idleLabels = { "F1 IDLE", "F2 BREATH" };

            for (int f = 0; f < 2; f++)
            {
                int cellX = f * topCellW;
                Color32[] frame = idles[f];
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 srcCol = frame[sy * FrameSize + sx];
                        if (srcCol.a < 128) continue;
                        for (int py = 0; py < PreviewScale; py++)
                        {
                            int dy = 256 + sy * PreviewScale + py;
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
                    for (int y = 256; y < ph; y++) preview[y * pw + cellX] = dividerCol;
                }
                DrawLabel(preview, pw, ph, cellX + 12, ph - 26, idleLabels[f], labelCol, 3);
            }

            // Top row floor line (Y=256) & Standing Crown Y=54 dashed line
            for (int y = 256; y < 259; y++)
                for (int x = 0; x < pw; x++)
                    preview[y * pw + x] = groundCol;

            int crownPy = 256 + StandingCrownY * PreviewScale;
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

            // Bottom Row (Y=0..255): 12 isolated vertical parts at 3x scale inside 128px wide cells
            for (int i = 0; i < parts.Length; i++)
            {
                int cellX = i * partTilePx;
                if (i > 0)
                {
                    for (int y = 0; y < 256; y++) preview[y * pw + cellX] = dividerCol;
                }

                Color32[] partPx = parts[i].GetPixels32();
                const int scale = 3;
                int offsetX = cellX + (partTilePx - FrameSize * scale) / 2;
                int offsetY = 24;

                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 srcCol = partPx[sy * FrameSize + sx];
                        if (srcCol.a < 128) continue;
                        for (int py = 0; py < scale; py++)
                        {
                            int dy = offsetY + sy * scale + py;
                            if (dy < 0 || dy >= 256) continue;
                            for (int px = 0; px < scale; px++)
                            {
                                int dx = offsetX + sx * scale + px;
                                if (dx >= cellX && dx < cellX + partTilePx) preview[dy * pw + dx] = srcCol;
                            }
                        }
                    }
                }

                DrawLabel(preview, pw, ph, cellX + 8, 256 - 22, specs[i].ShortLabel, partLabelCol, 2);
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
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'D': return new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x01, 0x0E };
                default: return new byte[7];
            }
        }
    }
}
