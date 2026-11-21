using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 12-Part & 2-Frame Idle Generator for Enemy_Shield (Heavy Riot Shield Trooper).
    /// Matches the uploaded reference (weathered steel riot helmet with rust spots + charcoal mask,
    /// ribbed heavy tactical vest, steel shoulder pauldron, bare forearm + fingerless gloves,
    /// tall tower riot shield with horizontal viewport slit, diagonal hazard stripe & rust damage,
    /// olive cargo pants + steel knee/shin guards + dark boots) scaled 1:1 to game proportions (Crown Y=54, H=55px, Y=0).
    /// </summary>
    public static class EnemyShieldPartsGenerator
    {
        private const int FrameSize = 64;
        private const int IdleFrameCount = 2;
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Shield/Parts";
        private const string IdleSheetRelPath = "Assets/Sprites/Enemies/Shield/Sheets/Enemy_Shield_Idle.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Shield/preview_shield_parts_and_idle_v1.png";

        // Shared part-local pivots (aligned across future Walk/Run/Jump/Fall/Bash/Groggy/Death bakers)
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.5f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(33.5f, 36.8f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 29.0f);

        // Shield local grip handle (on inner side bevel facing character)
        private static readonly Vector2 ShieldLocalGrip = new Vector2(27.0f, 32.0f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        // Palette matched to uploaded Shield reference + ink outline (#141215)
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);

        // Helmet & Steel Armor
        private static readonly Color32 ColSteelDark = new Color32(0x2D, 0x33, 0x3C, 0xFF);
        private static readonly Color32 ColSteelBase = new Color32(0x47, 0x50, 0x5E, 0xFF);
        private static readonly Color32 ColSteelHi = new Color32(0x6D, 0x78, 0x8A, 0xFF);
        private static readonly Color32 ColSteelSpec = new Color32(0x94, 0xA0, 0xB4, 0xFF);

        // Skin, Eye & Bandana Mask
        private static readonly Color32 ColMaskDark = new Color32(0x20, 0x23, 0x28, 0xFF);
        private static readonly Color32 ColMaskBase = new Color32(0x31, 0x36, 0x3D, 0xFF);
        private static readonly Color32 ColMaskHi = new Color32(0x45, 0x4B, 0x54, 0xFF);
        private static readonly Color32 ColSkinBase = new Color32(0xD9, 0x98, 0x6A, 0xFF);
        private static readonly Color32 ColSkinShadow = new Color32(0xAE, 0x70, 0x47, 0xFF);
        private static readonly Color32 ColSkinHi = new Color32(0xEC, 0xB2, 0x86, 0xFF);
        private static readonly Color32 ColEyeWhite = new Color32(0xEB, 0xE8, 0xEF, 0xFF);

        // Ribbed Armor Vest & Olive Fatigues
        private static readonly Color32 ColVestDark = new Color32(0x20, 0x24, 0x29, 0xFF);
        private static readonly Color32 ColVestBase = new Color32(0x34, 0x3A, 0x42, 0xFF);
        private static readonly Color32 ColVestHi = new Color32(0x4B, 0x53, 0x5E, 0xFF);
        private static readonly Color32 ColSleeveDark = new Color32(0x22, 0x28, 0x1F, 0xFF);
        private static readonly Color32 ColSleeveBase = new Color32(0x34, 0x3D, 0x30, 0xFF);
        private static readonly Color32 ColSleeveHi = new Color32(0x48, 0x54, 0x42, 0xFF);
        private static readonly Color32 ColGloveBase = new Color32(0x28, 0x2C, 0x34, 0xFF);
        private static readonly Color32 ColGloveDark = new Color32(0x1A, 0x1D, 0x22, 0xFF);

        // Cargo Pants, Drop-leg Pouch, Shin Guards, Boots
        private static readonly Color32 ColPantsFrontSh = new Color32(0x25, 0x2B, 0x22, 0xFF);
        private static readonly Color32 ColPantsFront = new Color32(0x36, 0x3E, 0x31, 0xFF);
        private static readonly Color32 ColPantsFrontHi = new Color32(0x49, 0x53, 0x43, 0xFF);
        private static readonly Color32 ColPantsBackSh = new Color32(0x1A, 0x1E, 0x18, 0xFF);
        private static readonly Color32 ColPantsBack = new Color32(0x26, 0x2B, 0x23, 0xFF);
        private static readonly Color32 ColHolsterDark = new Color32(0x1B, 0x1E, 0x1A, 0xFF);
        private static readonly Color32 ColHolsterBase = new Color32(0x2B, 0x30, 0x29, 0xFF);
        private static readonly Color32 ColHolsterHi = new Color32(0x42, 0x49, 0x3E, 0xFF);
        private static readonly Color32 ColBootUpper = new Color32(0x46, 0x38, 0x2E, 0xFF);
        private static readonly Color32 ColBootUpperBack = new Color32(0x32, 0x28, 0x21, 0xFF);
        private static readonly Color32 ColBootHi = new Color32(0x5E, 0x4C, 0x3F, 0xFF);
        private static readonly Color32 ColBootSole = new Color32(0x1F, 0x19, 0x15, 0xFF);

        // Riot Shield Plate + Hazard Stripe + Rust Patina
        private static readonly Color32 ColShieldDark = new Color32(0x3B, 0x41, 0x4A, 0xFF);
        private static readonly Color32 ColShieldBase = new Color32(0x58, 0x60, 0x6D, 0xFF);
        private static readonly Color32 ColShieldHi = new Color32(0x76, 0x80, 0x90, 0xFF);
        private static readonly Color32 ColShieldRim = new Color32(0x98, 0xA3, 0xB4, 0xFF);
        private static readonly Color32 ColHazardOrange = new Color32(0x9B, 0x4C, 0x2E, 0xFF);
        private static readonly Color32 ColHazardHi = new Color32(0xB8, 0x62, 0x3E, 0xFF);
        private static readonly Color32 ColHazardDark = new Color32(0x3F, 0x2E, 0x27, 0xFF);
        private static readonly Color32 ColRustDark = new Color32(0x4E, 0x31, 0x23, 0xFF);
        private static readonly Color32 ColRustBase = new Color32(0x6E, 0x44, 0x30, 0xFF);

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

        [MenuItem("Crow/Sprites/Generate Enemy Shield 12 Parts & Idle")]
        public static void GenerateAll()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Directory.CreateDirectory(absPartsDir);

            PartSpec[] specs =
            {
                BuildHead(absPartsDir),
                BuildTorso(absPartsDir),
                BuildPelvis(absPartsDir),
                BuildArmUpper(absPartsDir, "04_Arm_R_Upper.png", "04_RU", true),
                BuildArmLower(absPartsDir, "05_Arm_R_Lower.png", "05_RL", true),
                BuildArmUpper(absPartsDir, "06_Arm_L_Upper.png", "06_LU", false),
                BuildArmLower(absPartsDir, "07_Arm_L_Lower.png", "07_LL", false),
                BuildShield(absPartsDir),
                BuildLegThigh(absPartsDir, "09_Leg_Front_Thigh.png", "09_FT", true),
                BuildLegCalf(absPartsDir, "10_Leg_Front_Calf.png", "10_FC", true),
                BuildLegThigh(absPartsDir, "11_Leg_Back_Thigh.png", "11_BT", false),
                BuildLegCalf(absPartsDir, "12_Leg_Back_Calf.png", "12_BC", false),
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

            Debug.Log($"[EnemyShieldPartsGenerator] Generated 12 vertical 64x64 parts + Idle sheet -> {IdleSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"F1(Stand): {f1Metrics}\nF2(Breath): {f2Metrics} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        // =====================================================================
        // 01_Head: Steel Riot Helmet (with subtle rust) + Eye Slit + Charcoal Mask + Rear Tie
        // Matches 1:1 55px character head proportions (~13px tall)
        // =====================================================================
        private static PartSpec BuildHead(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            for (int y = 29; y <= 39; y++)
            {
                int xLo = 28;
                int xHi = 35;

                if (y == 39) { xLo = 30; xHi = 33; }
                else if (y == 38) { xLo = 29; xHi = 34; }
                else if (y >= 35) { xLo = 27; xHi = 36; } // Slightly flared helmet rim
                else if (y >= 32) { xLo = 28; xHi = 35; }
                else if (y == 31) { xLo = 29; xHi = 35; }
                else if (y == 30) { xLo = 29; xHi = 34; }
                else if (y == 29) { xLo = 30; xHi = 33; }

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;

                    if (y >= 35)
                    {
                        // Steel riot helmet crown + flared brim
                        if (y == 35)
                        {
                            cols[x, y] = (x <= 29) ? ColSteelDark : ((x >= 34) ? ColSteelHi : ColSteelBase);
                        }
                        else if (y >= 37 && x >= 31 && x <= 34)
                        {
                            // Highlight sheen + subtle rust patch on dome
                            cols[x, y] = (x == 31 && y == 37) ? ColRustBase : ColSteelHi;
                        }
                        else if (x <= 28)
                        {
                            cols[x, y] = (x == 28 && y == 36) ? ColRustDark : ColSteelDark;
                        }
                        else
                        {
                            cols[x, y] = ColSteelBase;
                        }
                    }
                    else if (y >= 32)
                    {
                        // Exposed face & eye under helmet brim
                        if (x == 28 && y >= 33)
                        {
                            cols[x, y] = ColSteelDark; // Helmet cheek ear-flap
                        }
                        else if (x <= 29)
                        {
                            cols[x, y] = ColSkinShadow;
                        }
                        else if (y == 34)
                        {
                            // Helmet brim shadow + stern angled brow
                            cols[x, y] = (x == 31 || x == 32) ? ColOutline : ColSkinShadow;
                        }
                        else if (y == 33)
                        {
                            if (x == 32 || x == 35) cols[x, y] = ColOutline;
                            else if (x == 31) cols[x, y] = ColEyeWhite;
                            else if (x == 34) cols[x, y] = ColSkinHi;
                            else cols[x, y] = ColSkinBase;
                        }
                        else // y == 32 (upper bandana over nose bridge)
                        {
                            if (x >= 32)
                                cols[x, y] = (x == 35) ? ColMaskHi : ColMaskBase;
                            else
                                cols[x, y] = ColMaskDark;
                        }
                    }
                    else
                    {
                        // Charcoal tactical lower-face mask
                        if (y == 31 && x >= 33)
                            cols[x, y] = ColMaskHi;
                        else if (x <= 30 || y == 29)
                            cols[x, y] = (x >= 32 && y == 29) ? ColMaskBase : ColMaskDark;
                        else
                            cols[x, y] = ColMaskBase;
                    }
                }
            }

            // Bandana rear knot tail (-X at y=31..32) + top steel helmet rivet highlight
            mask[27, 32] = true; cols[27, 32] = ColMaskBase;
            mask[26, 31] = true; cols[26, 31] = ColMaskDark;
            cols[32, 38] = ColSteelSpec;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "01_Head.png"));
            return new PartSpec { FileName = "01_Head.png", ShortLabel = "01" };
        }

        // =====================================================================
        // 02_Torso: Armored Ribbed Riot Plate Vest (12x20 athletic armored silhouette)
        // =====================================================================
        private static PartSpec BuildTorso(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Slim-armored tactical silhouette (waist x=29..34, armored chest x=27..35)
            for (int y = 24; y <= 39; y++)
            {
                int xLo = y <= 25 ? 29 : (y <= 30 ? 28 : (y <= 36 ? 27 : (y == 37 ? 28 : 29)));
                int xHi = y <= 25 ? 34 : (y <= 36 ? 35 : (y == 37 ? 35 : (y == 38 ? 34 : 33)));

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (y == 24 || x == xLo)
                        cols[x, y] = ColVestDark;
                    else if (x >= 34 || (y >= 36 && x >= 30 && x <= 33))
                        cols[x, y] = ColVestHi;
                    else
                        cols[x, y] = ColVestBase;
                }
            }

            // Olive collar under plate carrier
            for (int x = 29; x <= 33; x++)
            {
                mask[x, 40] = true;
                cols[x, 40] = (x >= 31) ? ColSleeveHi : ColSleeveDark;
            }
            mask[29, 41] = true; cols[29, 41] = ColSleeveHi;
            mask[30, 41] = true; cols[30, 41] = ColSleeveBase;

            // Ribbed ballistic MOLLE armor rows across chest & abdomen (y=26..34)
            for (int y = 26; y <= 34; y++)
            {
                bool isRibGroove = (y == 28 || y == 31 || y == 34);
                for (int x = 28; x <= 34; x++)
                {
                    if (!mask[x, y]) continue;
                    if (isRibGroove)
                    {
                        cols[x, y] = ColVestDark;
                    }
                    else
                    {
                        cols[x, y] = (x >= 33) ? ColVestHi : ((x <= 29) ? ColVestDark : ColVestBase);
                    }
                }
            }

            // Vertical chest shoulder-harness straps (x=29 & x=33, y=35..38) + steel buckles
            for (int y = 35; y <= 38; y++)
            {
                if (mask[29, y]) cols[29, y] = (y == 35) ? ColSteelHi : ColHolsterDark;
                if (mask[33, y]) cols[33, y] = (y == 35) ? ColSteelSpec : ColVestDark;
            }

            // Waist belt bottom trim
            for (int x = 29; x <= 34; x++)
            {
                cols[x, 24] = ColOutline;
                cols[x, 25] = (x == 31 || x == 32) ? ColSteelHi : ColHolsterDark;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "02_Torso.png"));
            return new PartSpec { FileName = "02_Torso.png", ShortLabel = "02" };
        }

        // =====================================================================
        // 03_Pelvis: Heavy Tactical Belt + Side Hip Pouch (8px waist)
        // =====================================================================
        private static PartSpec BuildPelvis(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            for (int x = 29; x <= 34; x++)
            {
                mask[x, 34] = true;
                cols[x, 34] = (x == 31 || x == 32) ? ColSteelHi : ColHolsterDark;
            }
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
        // 04 & 06) Upper Arm: Rounded Steel Shoulder Pauldron (Front Right) + Olive Combat Sleeve
        // =====================================================================
        private static PartSpec BuildArmUpper(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            for (int y = 30; y <= 37; y++)
            {
                int xLo = y >= 35 ? 30 : 31;
                int xHi = isFront && y >= 34 ? 33 : 32; // Front steel shoulder pad slightly proud
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (isFront && y >= 34)
                    {
                        // Steel shoulder pauldron with crisp specular highlight
                        if (y == 37 || x == 33) cols[x, y] = ColSteelHi;
                        else if (y == 34) cols[x, y] = ColSteelDark;
                        else cols[x, y] = ColSteelBase;
                    }
                    else if (isFront)
                    {
                        cols[x, y] = (x == xHi) ? ColSleeveHi : ColSleeveBase;
                    }
                    else
                    {
                        cols[x, y] = (x == xHi) ? ColSleeveBase : ColSleeveDark;
                    }
                }
            }

            if (isFront)
            {
                cols[32, 36] = ColSteelSpec;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 05 & 07) Lower Arm: Rolled Sleeve Cuff + Exposed Bare Forearm + Dark Fingerless Gloves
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

                    if (y >= 35)
                    {
                        cols[x, y] = isFront ? (x == 32 ? ColSleeveHi : ColSleeveBase) : (x == 32 ? ColSleeveBase : ColSleeveDark);
                    }
                    else if (y >= 31)
                    {
                        cols[x, y] = isFront ? (x == 32 ? ColSkinHi : ColSkinBase) : (x == 32 ? ColSkinBase : ColSkinShadow);
                    }
                    else if (y == 30)
                    {
                        cols[x, y] = isFront ? (x == 32 ? ColGloveBase : ColGloveDark) : ColGloveDark;
                    }
                    else // y == 29 fingerless exposed fingertips
                    {
                        cols[x, y] = isFront ? ColSkinBase : ColSkinShadow;
                    }
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 08_Shield: Heavy 3/4 Side-Angled Riot Tower Shield (~13x46)
        // Guards from helmet brow down to shins/ankles while preserving strong 3/4 +X perspective:
        // Thick 3px dark steel inner side flange (x=26..28) + angled +X outer steel plate (x=29..37)
        // =====================================================================
        private static PartSpec BuildShield(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Interior width: x=26..37 (12px? Wait: x=26..36 -> 11px interior = 13px total width with 1px outline!)
            // Interior height: y=10..53 (44px interior = 46px tall with 1px outline -> covers shin-to-helmet brow!)
            for (int y = 10; y <= 53; y++)
            {
                int xLo = 26;
                int xHi = 36;

                if (y == 53 || y == 10) { xLo = 27; xHi = 35; }
                else if (y == 52 || y == 11) { xHi = 35; }
                if (y <= 13 && xHi > 35) xHi = 35; // Bottom-right chipped steel battle damage

                for (int x = xLo; x <= xHi; x++)
                {
                    // Foreshortened horizontal armored viewport slit aligned near eye level: x=30..34, y=45..48
                    if (x >= 30 && x <= 34 && y >= 45 && y <= 48)
                    {
                        continue;
                    }

                    mask[x, y] = true;

                    // Left 3 columns (x=26..28): thick dark armored steel edge/return flange facing camera-back
                    if (x == 26)
                    {
                        cols[x, y] = ColShieldDark;
                    }
                    else if (x == 27)
                    {
                        cols[x, y] = (y >= 30 && y <= 34) ? ColOutline : ColVestBase; // Inner frame shadow & handle mount
                    }
                    else if (x == 28)
                    {
                        cols[x, y] = ColShieldDark;
                    }
                    else
                    {
                        // Outer +X-facing angled steel armor plate (x=29..36)
                        if (x == xHi || y == 53)
                            cols[x, y] = ColShieldRim;
                        else if (x >= 34)
                            cols[x, y] = ColShieldHi;
                        else if (y <= 11)
                            cols[x, y] = ColShieldDark;
                        else
                            cols[x, y] = ColShieldBase;

                        // Reinforced viewport slit bevel frame
                        if (y == 49 && x >= 29 && x <= 35)
                            cols[x, y] = ColShieldHi;
                        else if (y == 44 && x >= 29 && x <= 35)
                            cols[x, y] = ColShieldRim;
                        else if ((x == 29 || x == 35) && y >= 44 && y <= 49)
                            cols[x, y] = ColShieldDark;

                        // Bold diagonal rusted hazard stripe band across upper-mid shield (y=36..40)
                        if (y >= 36 && y <= 40)
                        {
                            int diag = (x + y) % 4;
                            if (diag == 0 || diag == 1)
                                cols[x, y] = (x >= 34) ? ColHazardHi : ColHazardOrange;
                            else
                                cols[x, y] = ColHazardDark;
                        }
                    }
                }
            }

            // Battle-worn rust & scratch weathering along bottom & upper corners
            int[] rustX = { 31, 32, 33, 34, 35, 32, 33, 34, 35, 29, 30, 34, 35 };
            int[] rustY = { 10, 10, 10, 11, 12, 11, 12, 12, 13, 11, 12, 51, 52 };
            for (int i = 0; i < rustX.Length; i++)
            {
                if (mask[rustX[i], rustY[i]])
                {
                    cols[rustX[i], rustY[i]] = (i % 2 == 0) ? ColRustBase : ColRustDark;
                }
            }
            if (mask[31, 26]) cols[31, 26] = ColShieldHi;
            if (mask[32, 27]) cols[32, 27] = ColShieldRim;
            if (mask[33, 28]) cols[33, 28] = ColShieldDark;
            if (mask[32, 19]) cols[32, 19] = ColShieldHi;
            if (mask[33, 20]) cols[33, 20] = ColShieldDark;

            // Steel rivets along rear armor seam (x=29)
            int[] rivetY = { 15, 24, 33, 42, 51 };
            foreach (int ry in rivetY)
            {
                if (mask[29, ry]) cols[29, ry] = ColShieldRim;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "08_Shield.png"));
            return new PartSpec { FileName = "08_Shield.png", ShortLabel = "08" };
        }

        // =====================================================================
        // 09 & 11) Thighs: Olive Cargo Pants + Front Drop-Leg Holster Pouch
        // =====================================================================
        private static PartSpec BuildLegThigh(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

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
                cols[30, 34] = ColHolsterDark;
                cols[31, 34] = ColHolsterBase;
                cols[32, 34] = ColHolsterHi;

                for (int y = 30; y <= 33; y++)
                {
                    cols[31, y] = (y == 33) ? ColHolsterHi : ColHolsterDark;
                    cols[32, y] = (y == 32) ? ColHolsterHi : ColHolsterBase;
                }
                cols[30, 31] = ColHolsterDark;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 10 & 12) Calves + Metallic Knee Cap + Steel Shin Guards + Tactical Boots (matched 10_FC / 12_BC)
        // =====================================================================
        private static PartSpec BuildLegCalf(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Calf column y=30..41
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

            // Rounded metallic knee guard (y=38..40 on front edge x=31..33)
            mask[33, 39] = true;
            cols[33, 39] = isFront ? ColSteelSpec : ColSteelHi;
            cols[32, 40] = isFront ? ColSteelHi : ColSteelBase;
            cols[32, 39] = isFront ? ColSteelBase : ColSteelDark;
            cols[32, 38] = isFront ? ColSteelDark : ColSteelDark;
            cols[31, 39] = ColSteelDark;

            // Armored steel shin plate down the front shin (y=31..36, x=31..32)
            for (int y = 31; y <= 36; y++)
            {
                cols[32, y] = isFront ? ((y >= 34) ? ColSteelSpec : ColSteelHi) : ColSteelBase;
                cols[31, y] = isFront ? ColSteelBase : ColSteelDark;
            }

            // Boots: x=30..35, y=27..30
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
        // Standing Idle Assembly (Matched 1:1 to reference F1 IDLE / F2 BREATH, Crown Y=54, Ground Y=0)
        // =====================================================================
        private static string AssembleIdleFrame(Texture2D[] parts, bool isBreathDown, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];
            float breathY = isBreathDown ? -1.0f : 0.0f;

            Vector2 pelvisWorld = new Vector2(30.5f, 26.5f);
            float torsoPitchDeg = isBreathDown ? 1.5f : 0.0f;
            float torsoCCWDeg = -torsoPitchDeg;

            Vector2 waistWorld = pelvisWorld + new Vector2(0f, 0.5f);
            Vector2 torsoPos = waistWorld + new Vector2(0f, breathY);
            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // Back leg (left leg bracing forward-right behind shield!)
            Vector2 backHipWorld = pelvisWorld + new Vector2(0.8f, -2.0f);
            float backThighDeg = 22f;
            float backCalfDeg = 4f;
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, backThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, backThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, backCalfDeg);

            // Back arm (Left arm tucked forward bracing the shield handle)
            Vector2 leftShieldGrip = torsoPos + new Vector2(6.5f, 5.5f);
            SolveElbowDownTwoBoneIK(
                leftShoulderWorld,
                leftShieldGrip,
                6.8f,
                7.2f,
                bendSign: -1f,
                out float leftUpperDeg,
                out float leftLowerDeg,
                out Vector2 leftElbowWorld);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, leftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, leftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, 0f);

            // Front leg (right planted brace leg on rear side)
            Vector2 frontHipWorld = pelvisWorld + new Vector2(-1.0f, -2.0f);
            float frontThighDeg = -14f;
            float frontCalfDeg = 2f;
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, frontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, frontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, frontCalfDeg);

            // Torso
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // Head (strictly 0-deg unrotated)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // Front Right Arm reaching forward with steel pauldron + bare forearm to grip the shield's inner side flange!
            Vector2 shieldGripTarget = torsoPos + new Vector2(6.2f, 5.5f);
            SolveElbowDownTwoBoneIK(
                rightShoulderWorld,
                shieldGripTarget,
                6.8f,
                7.2f,
                bendSign: -1f,
                out float rightUpperDeg,
                out float rightLowerDeg,
                out Vector2 rightElbowWorld);

            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, rightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, rightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            // Heavy 3/4 Foreshortened Tower Riot Shield held forward (+X) guarding from shins to helmet brow
            Vector2 shieldWorldPos = torsoPos + new Vector2(6.5f, -1.5f);
            BlitRotatedPart(parts[7], buf, ShieldLocalGrip, shieldWorldPos, -2.0f);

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

        // =====================================================================
        // Pixel Assembly & Importer Helpers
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
                    name = $"Enemy_Shield_Idle_{i}",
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
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1C, 0x12, 0x11, 0x11, 0x11, 0x12, 0x1C };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case '_': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F };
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
