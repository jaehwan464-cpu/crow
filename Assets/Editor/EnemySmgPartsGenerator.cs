using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 12-Part & 2-Frame Idle Generator for Enemy_SMG (Submachine Gun Trooper).
    /// Matches the uploaded SMG reference (olive ribbed beanie + fierce eye + charcoal-olive bandana with rear tie knot,
    /// olive tactical vest with diagonal brown strap & 3 vertical chest SMG mag pouches, rolled-sleeve skin forearms + black gloves,
    /// MP5-style SMG with folding stock, vertical mag & muzzle, olive cargo pants with front drop-leg pouch & brown tactical boots)
    /// scaled 1:1 to slim Enemy_Knife/Enemy_Pistol human proportions (Crown Y=54, Height=55px, Ground Y=0).
    /// </summary>
    public static class EnemySmgPartsGenerator
    {
        private const int FrameSize = 64;
        private const int IdleFrameCount = 2;
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/SMG/Parts";
        private const string IdleSheetRelPath = "Assets/Sprites/Enemies/SMG/Sheets/Enemy_SMG_Idle.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/SMG/preview_smg_parts_and_idle_v1.png";

        // Exact part-local pivots aligned to Enemy_Knife / Enemy_Pistol proportions (shared across future SMG bakers)
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.8f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(33.5f, 36.8f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 29.0f);

        // Horizontal MP5 SMG local pivots (+X forward barrel, -X folding stock, -Y grip & mag)
        private static readonly Vector2 SmgLocalTriggerGrip = new Vector2(27.0f, 30.2f);
        private static readonly Vector2 SmgLocalForegrip = new Vector2(35.8f, 31.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        // Palette: Tactical All-Black / Charcoal-Graphite Spec-Ops SMG Trooper + crisp #141215 outline
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);      // #141215

        // Head: Matte black knit beanie + tan eye slit + deep black tactical bandana mask
        private static readonly Color32 ColBeanieDark = new Color32(0x1D, 0x1F, 0x24, 0xFF);   // #1D1F24
        private static readonly Color32 ColBeanieBase = new Color32(0x2B, 0x2E, 0x35, 0xFF);   // #2B2E35
        private static readonly Color32 ColBeanieHi = new Color32(0x3F, 0x44, 0x4E, 0xFF);     // #3F444E
        private static readonly Color32 ColMaskDark = new Color32(0x19, 0x1B, 0x1F, 0xFF);     // #191B1F
        private static readonly Color32 ColMaskBase = new Color32(0x25, 0x28, 0x2E, 0xFF);     // #25282E
        private static readonly Color32 ColMaskHi = new Color32(0x37, 0x3B, 0x43, 0xFF);       // #373B43
        private static readonly Color32 ColSkinBase = new Color32(0xD9, 0x98, 0x6A, 0xFF);     // #D9986A
        private static readonly Color32 ColSkinShadow = new Color32(0xAE, 0x70, 0x47, 0xFF);   // #AE7047
        private static readonly Color32 ColSkinHi = new Color32(0xEC, 0xB2, 0x86, 0xFF);       // #ECB286
        private static readonly Color32 ColEyeWhite = new Color32(0xEB, 0xE8, 0xEF, 0xFF);

        // Torso: Black tactical combat jacket + charcoal diagonal sling strap + 3 chest SMG pouches
        private static readonly Color32 ColJacketDark = new Color32(0x1B, 0x1D, 0x21, 0xFF);   // #1B1D21
        private static readonly Color32 ColJacketBase = new Color32(0x27, 0x2A, 0x30, 0xFF);   // #272A30
        private static readonly Color32 ColJacketHi = new Color32(0x3A, 0x3F, 0x48, 0xFF);     // #3A3F48
        private static readonly Color32 ColVestDark = new Color32(0x20, 0x23, 0x29, 0xFF);     // #202329
        private static readonly Color32 ColVestBase = new Color32(0x31, 0x36, 0x3E, 0xFF);     // #31363E
        private static readonly Color32 ColVestHi = new Color32(0x47, 0x4D, 0x58, 0xFF);       // #474D58
        private static readonly Color32 ColStrapDark = new Color32(0x1E, 0x1F, 0x23, 0xFF);    // #1E1F23
        private static readonly Color32 ColStrapBase = new Color32(0x2F, 0x33, 0x3A, 0xFF);    // #2F333A
        private static readonly Color32 ColStrapHi = new Color32(0x52, 0x58, 0x64, 0xFF);      // #525864 (matte steel buckle/strap edge)

        // Arms: Black rolled sleeve + bare skin forearm + black tactical glove
        private static readonly Color32 ColSleeveDark = new Color32(0x1A, 0x1C, 0x20, 0xFF);
        private static readonly Color32 ColSleeveBase = new Color32(0x27, 0x2A, 0x30, 0xFF);
        private static readonly Color32 ColSleeveHi = new Color32(0x3A, 0x3F, 0x48, 0xFF);
        private static readonly Color32 ColGloveBase = new Color32(0x2A, 0x2E, 0x36, 0xFF);    // #2A2E36
        private static readonly Color32 ColGloveDark = new Color32(0x1B, 0x1D, 0x22, 0xFF);    // #1B1D22

        // Legs: Black tactical cargo pants + matte black drop-leg pouch + black combat boots
        private static readonly Color32 ColPantsFrontSh = new Color32(0x1C, 0x1E, 0x22, 0xFF); // #1C1E22
        private static readonly Color32 ColPantsFront = new Color32(0x28, 0x2B, 0x31, 0xFF);   // #282B31
        private static readonly Color32 ColPantsFrontHi = new Color32(0x3B, 0x40, 0x48, 0xFF); // #3B4048
        private static readonly Color32 ColPantsBackSh = new Color32(0x16, 0x18, 0x1B, 0xFF);
        private static readonly Color32 ColPantsBack = new Color32(0x1F, 0x22, 0x27, 0xFF);
        private static readonly Color32 ColHolsterDark = new Color32(0x17, 0x19, 0x1D, 0xFF);  // #17191D
        private static readonly Color32 ColHolsterBase = new Color32(0x26, 0x2A, 0x31, 0xFF);  // #262A31
        private static readonly Color32 ColHolsterHi = new Color32(0x43, 0x49, 0x54, 0xFF);    // #434954
        private static readonly Color32 ColBootUpper = new Color32(0x26, 0x29, 0x2E, 0xFF);    // #26292E
        private static readonly Color32 ColBootUpperBack = new Color32(0x1C, 0x1E, 0x22, 0xFF);
        private static readonly Color32 ColBootHi = new Color32(0x3D, 0x42, 0x4A, 0xFF);
        private static readonly Color32 ColBootSole = new Color32(0x17, 0x18, 0x1B, 0xFF);     // #17181B

        // Weapon: MP5-style SMG (steel-blue highlights so weapon pops crisply over black uniform)
        private static readonly Color32 ColSmgDark = new Color32(0x1E, 0x23, 0x2C, 0xFF);      // #1E232C
        private static readonly Color32 ColSmgBody = new Color32(0x37, 0x41, 0x50, 0xFF);      // #374150
        private static readonly Color32 ColSmgMetal = new Color32(0x58, 0x67, 0x7D, 0xFF);     // #58677D
        private static readonly Color32 ColSmgHi = new Color32(0x88, 0x9B, 0xB8, 0xFF);        // #889BB8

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

        [MenuItem("Crow/Sprites/Generate Enemy SMG 12 Parts & Idle")]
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
                BuildSMG(absPartsDir),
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

            Debug.Log($"[EnemySmgPartsGenerator] Generated 12 vertical 64x64 parts + Idle sheet -> {IdleSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"F1(Stand): {f1Metrics}\nF2(Breath): {f2Metrics} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        // =====================================================================
        // 01_Head: Olive Knit Beanie + Fierce Eye Slit + Charcoal-Olive Bandana + Rear Knot
        // Proportioned 1:1 to Enemy_Knife / Enemy_Pistol (~12x13)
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
                        // Olive knit beanie crown + folded ribbed cuff (tight knit cap contour, no visor)
                        if (y == 35)
                        {
                            cols[x, y] = (x <= 29) ? ColBeanieDark : ((x % 2 == 1) ? ColBeanieHi : ColBeanieBase);
                        }
                        else if (y == 36)
                        {
                            // Folded cuff top ridge shadow separation
                            cols[x, y] = (x <= 29) ? ColBeanieDark : ColBeanieBase;
                        }
                        else if (y >= 37 && x >= 31 && x <= 34)
                        {
                            cols[x, y] = (x == 32 && y == 37) ? ColBeanieBase : ColBeanieHi;
                        }
                        else if (x <= 28)
                        {
                            cols[x, y] = ColBeanieDark;
                        }
                        else
                        {
                            cols[x, y] = ColBeanieBase;
                        }
                    }
                    else if (y >= 32)
                    {
                        // Exposed face & fierce eye under knit beanie cuff
                        if (x == 28 && y >= 33)
                        {
                            cols[x, y] = ColBeanieDark;
                        }
                        else if (x <= 29)
                        {
                            cols[x, y] = ColSkinShadow;
                        }
                        else if (y == 34)
                        {
                            // Knit cuff shadow + angled fierce brow
                            cols[x, y] = (x == 31 || x == 32) ? ColOutline : ColSkinShadow;
                        }
                        else if (y == 33)
                        {
                            if (x == 32 || x == 35) cols[x, y] = ColOutline;
                            else if (x == 31) cols[x, y] = ColEyeWhite;
                            else if (x == 34) cols[x, y] = ColSkinHi;
                            else cols[x, y] = ColSkinBase;
                        }
                        else // y == 32 (upper bandana bridge over nose)
                        {
                            if (x >= 32)
                                cols[x, y] = (x == 35) ? ColMaskHi : ColMaskBase;
                            else
                                cols[x, y] = ColMaskDark;
                        }
                    }
                    else
                    {
                        // Lower-face tactical bandana mask (y=29..31) with slight crease highlight
                        if (y == 31 && x >= 33)
                            cols[x, y] = ColMaskHi;
                        else if (x <= 30 || y == 29)
                            cols[x, y] = (x >= 32 && y == 29) ? ColMaskBase : ColMaskDark;
                        else
                            cols[x, y] = ColMaskBase;
                    }
                }
            }

            // Soft curved beanie cuff edge & bandana rear knot tail (-X at y=31..32)
            mask[27, 32] = true; cols[27, 32] = ColMaskBase;
            mask[26, 31] = true; cols[26, 31] = ColMaskDark;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "01_Head.png"));
            return new PartSpec { FileName = "01_Head.png", ShortLabel = "01" };
        }

        // =====================================================================
        // 02_Torso: Slim Olive Jacket + Diagonal Brown Strap + 3 Vertical Chest SMG Mag Pouches (11x20)
        // =====================================================================
        private static PartSpec BuildTorso(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Slim torso matching Pistol/Knife silhouette (8px waist, 11px chest outline)
            for (int y = 24; y <= 39; y++)
            {
                int xLo = y <= 25 ? 29 : (y <= 30 ? 28 : (y <= 36 ? 27 : (y == 37 ? 28 : 29)));
                int xHi = y <= 25 ? 34 : (y <= 36 ? 35 : (y == 37 ? 35 : (y == 38 ? 34 : 33)));

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (y == 24 || x == xLo)
                        cols[x, y] = ColJacketDark;
                    else if (x >= 34 || (y >= 36 && x >= 30 && x <= 33))
                        cols[x, y] = ColJacketHi;
                    else
                        cols[x, y] = ColJacketBase;
                }
            }

            // Stand collar (y=40..41, slimmed)
            for (int x = 29; x <= 33; x++)
            {
                mask[x, 40] = true;
                cols[x, 40] = (x >= 31) ? ColJacketHi : ColJacketDark;
            }
            mask[29, 41] = true; cols[29, 41] = ColJacketHi;
            mask[30, 41] = true; cols[30, 41] = ColJacketBase;

            // Diagonal dark brown chest strap across upper chest (from back shoulder +X down to center chest)
            for (int t = 0; t <= 8; t++)
            {
                int sx = 34 - Mathf.RoundToInt(t * 0.55f); // 34 -> 30
                int sy = 38 - t;                           // 38 -> 30
                if (sx >= 28 && sx <= 35 && sy >= 29 && sy <= 39 && mask[sx, sy])
                {
                    cols[sx, sy] = ColStrapBase;
                    if (sx - 1 >= 28 && mask[sx - 1, sy]) cols[sx - 1, sy] = ColStrapDark;
                    if (sx + 1 <= 35 && t <= 6 && mask[sx + 1, sy]) cols[sx + 1, sy] = ColStrapHi;
                }
            }

            // Tactical chest rig base + 3 vertical SMG magazine pouches (x=29..34, y=26..32)
            for (int y = 26; y <= 31; y++)
            {
                for (int x = 29; x <= 34; x++)
                {
                    if (!mask[x, y]) continue;
                    // Pouch dividers on columns 30/32 or distinct 3 ribs: x=29(left pouch), x=31(mid pouch), x=33..34(right pouch)
                    bool isGap = (x == 30 || x == 32);
                    if (y == 26)
                    {
                        cols[x, y] = ColVestDark; // bottom trim of pouches
                    }
                    else if (y == 31)
                    {
                        // Pouch flap highlight
                        cols[x, y] = isGap ? ColVestDark : ColVestHi;
                    }
                    else
                    {
                        if (isGap)
                            cols[x, y] = ColOutline;
                        else
                            cols[x, y] = (x == 34 || y == 30) ? ColVestHi : ColVestBase;
                    }
                }
            }

            // Bottom waist hem/belt top dark strip (y=24..25)
            for (int x = 29; x <= 34; x++)
            {
                cols[x, 24] = ColOutline;
                cols[x, 25] = (x == 31 || x == 32) ? ColStrapHi : ColStrapDark;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "02_Torso.png"));
            return new PartSpec { FileName = "02_Torso.png", ShortLabel = "02" };
        }

        // =====================================================================
        // 03_Pelvis: Slim Olive Cargo Hip + Dark Tactical Belt (8px waist)
        // =====================================================================
        private static PartSpec BuildPelvis(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            for (int x = 29; x <= 34; x++)
            {
                mask[x, 34] = true;
                cols[x, 34] = (x == 31 || x == 32) ? ColStrapHi : ColStrapDark;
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
        // 04 & 06) Upper Arm: Olive Rolled Combat Sleeve (y=30..37 -> 5x10)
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
        // 05 & 07) Lower Arm: Rolled Olive Cuff + Bare Tan Forearm + Black Tactical Glove (y=29..37 -> 4x11)
        // Matches 06_LU / 07_LL in the uploaded reference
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
                        // Rolled sleeve top cuff
                        cols[x, y] = isFront ? (x == 32 ? ColSleeveHi : ColSleeveBase) : (x == 32 ? ColSleeveBase : ColSleeveDark);
                    }
                    else if (y >= 31)
                    {
                        // Exposed forearm skin
                        cols[x, y] = isFront ? (x == 32 ? ColSkinHi : ColSkinBase) : (x == 32 ? ColSkinBase : ColSkinShadow);
                    }
                    else
                    {
                        // Black tactical glove (y=29..30)
                        cols[x, y] = isFront ? (x == 32 ? ColGloveBase : ColGloveDark) : ColGloveDark;
                    }
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 08_SMG: Horizontal 0-deg MP5-Style Submachine Gun (+X Barrel, -X Folding Stock, -Y Mag & Grip)
        // Iconic 2-handed SMG silhouette clearly distinct from Pistol
        // =====================================================================
        private static PartSpec BuildSMG(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // 1. Rear folding stock (-X: x=21..25)
            mask[21, 33] = true; cols[21, 33] = ColSmgDark;
            mask[21, 32] = true; cols[21, 32] = ColSmgDark;
            mask[21, 31] = true; cols[21, 31] = ColSmgDark;
            for (int x = 22; x <= 25; x++)
            {
                mask[x, 33] = true; cols[x, 33] = ColSmgMetal;
            }
            mask[22, 31] = true; cols[22, 31] = ColSmgBody;
            mask[24, 32] = true; cols[24, 32] = ColSmgDark;
            mask[25, 32] = true; cols[25, 32] = ColSmgBody;

            // 2. Upper & lower receiver (x=26..33, y=32..34)
            for (int x = 26; x <= 33; x++)
            {
                mask[x, 32] = true; cols[x, 32] = ColSmgBody;
                mask[x, 33] = true; cols[x, 33] = (x >= 28 && x <= 32) ? ColSmgHi : ColSmgMetal;
            }
            // Rear sight / optic rail drum on top of receiver
            mask[27, 34] = true; cols[27, 34] = ColSmgMetal;
            mask[30, 34] = true; cols[30, 34] = ColSmgHi;
            mask[31, 34] = true; cols[31, 34] = ColSmgMetal;

            // 3. Pistol grip angled slightly back (x=26..27, y=28..31) + trigger guard dot
            mask[27, 31] = true; cols[27, 31] = ColSmgDark;
            mask[26, 30] = true; cols[26, 30] = ColSmgBody;
            mask[27, 30] = true; cols[27, 30] = ColSmgDark;
            mask[26, 29] = true; cols[26, 29] = ColSmgDark;
            mask[27, 29] = true; cols[27, 29] = ColSmgDark;
            mask[26, 28] = true; cols[26, 28] = ColSmgBody;
            mask[28, 31] = true; cols[28, 31] = ColSmgDark; // trigger guard front loop

            // 4. Long curved/straight SMG box magazine dropping below receiver (x=30..32, y=25..31)
            mask[31, 31] = true; cols[31, 31] = ColSmgMetal;
            mask[30, 31] = true; cols[30, 31] = ColSmgBody;
            for (int y = 26; y <= 30; y++)
            {
                int mx = y <= 27 ? 31 : 30;
                mask[mx, y] = true; cols[mx, y] = ColSmgBody;
                mask[mx + 1, y] = true; cols[mx + 1, y] = (y == 28 || y == 30) ? ColSmgHi : ColSmgMetal;
            }
            mask[31, 25] = true; cols[31, 25] = ColSmgDark;
            mask[32, 25] = true; cols[32, 25] = ColSmgBody;

            // 5. Ribbed tactical handguard / foregrip (x=34..37, y=31..33)
            for (int x = 34; x <= 37; x++)
            {
                mask[x, 31] = true; cols[x, 31] = ColSmgDark;
                mask[x, 32] = true; cols[x, 32] = (x % 2 == 0) ? ColSmgBody : ColSmgMetal;
                mask[x, 33] = true; cols[x, 33] = ColSmgHi;
            }

            // 6. Extended barrel + front sight post + muzzle brake (x=38..41)
            mask[38, 33] = true; cols[38, 33] = ColSmgHi;
            mask[38, 34] = true; cols[38, 34] = ColSmgMetal; // Front sight hood
            mask[39, 32] = true; cols[39, 32] = ColSmgMetal;
            mask[40, 32] = true; cols[40, 32] = ColSmgHi;    // Flash hider / muzzle
            mask[41, 32] = true; cols[41, 32] = ColSmgMetal;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "08_SMG.png"));
            return new PartSpec { FileName = "08_SMG.png", ShortLabel = "08" };
        }

        // =====================================================================
        // 09 & 11) Thighs: Slim Olive Cargo Pants + Front Drop-Leg Pouch/Holster (rounded hip pivot)
        // =====================================================================
        private static PartSpec BuildLegThigh(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // y=27..38 interior -> 3px column (x=30..32) + rounded hip cap at y=38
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
                // Dark drop-leg holster/utility pouch on outer front thigh (matching 09_FT in ref)
                cols[30, 34] = ColHolsterDark;
                cols[31, 34] = ColHolsterBase;
                cols[32, 34] = ColHolsterHi; // Top thigh strap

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
        // 10 & 12) Calves + Dark-Brown Combat Boots (8x17 matching Knife / Pistol)
        // =====================================================================
        private static PartSpec BuildLegCalf(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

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

            if (isFront)
            {
                // Knee pad seam / pant crease
                cols[32, 38] = ColPantsFrontHi;
                cols[31, 38] = ColPantsFrontSh;
                cols[30, 38] = ColPantsFrontSh;
            }

            // Rugged brown tactical boots: x=30..35, y=27..30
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
        // Standing Idle Assembly (Matched 1:1 to Knife/Pistol height=55px, Crown Y=54, Ground Y=0)
        // 2-Handed Low-Ready SMG Carry: Barrel angled downward ~-26 deg across waist/thigh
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

            // Back leg (wide A-stance rear leg)
            Vector2 backHipWorld = pelvisWorld + new Vector2(-1.6f, -2.0f);
            float backThighDeg = -22f;
            float backCalfDeg = -6f;
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, backThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, backThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, backCalfDeg);

            // SMG ergonomic two-handed low-ready pose across torso/waist (-21 deg pitch)
            float smgAngleCCW = isBreathDown ? -23.0f : -20.5f;
            Vector2 smgGripTarget = torsoPos + new Vector2(-0.2f, 5.2f);

            // Solve Right Arm 2-bone elbow-down IK to reach the SMG pistol grip cleanly
            SolveElbowDownTwoBoneIK(
                rightShoulderWorld,
                smgGripTarget,
                6.8f,
                7.2f,
                bendSign: -1f,
                out float rightUpperDeg,
                out float rightLowerDeg,
                out Vector2 rightElbowWorld);

            // Solve Left Arm (Support arm) 2-bone elbow-DOWN IK so upper arm hangs naturally down along ribs
            // and forearm angles forward up to support underneath the ribbed handguard (ergonomic human bend)
            Vector2 smgForegripTarget = TransformLocalToWorld(SmgLocalForegrip + new Vector2(-0.2f, -0.6f), SmgLocalTriggerGrip, smgAngleCCW, smgGripTarget);
            SolveElbowDownTwoBoneIK(
                leftShoulderWorld,
                smgForegripTarget,
                6.8f,
                7.2f,
                bendSign: -1f,
                out float leftUpperDeg,
                out float leftLowerDeg,
                out Vector2 leftElbowWorld);

            // Back arm (Left arm) behind torso/SMG foregrip
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, leftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, leftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, 0f);

            // Front leg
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

            // SMG weapon in front of torso
            BlitRotatedPart(parts[7], buf, SmgLocalTriggerGrip, smgGripTarget, smgAngleCCW);

            // Re-stamp Left Gloved Support Hand cupping over the bottom of the ribbed handguard so both hands read clearly
            Color32[] leftCupHandLayer = new Color32[FrameSize * FrameSize];
            int gx = Mathf.RoundToInt(smgForegripTarget.x);
            int gy = Mathf.RoundToInt(smgForegripTarget.y);
            DrawSupportGloveCap(leftCupHandLayer, gx, gy);
            AddLayerOutline(leftCupHandLayer, ColOutline);
            AlphaComposite(leftCupHandLayer, buf);

            // Front arm (Right arm gripping rear trigger grip)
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

            // Default arm orientation in 0-deg sprite points straight down (-90 deg)
            float upperWorldAngleDeg = dirDeg + bendSign * angleA;
            upperDegCCW = upperWorldAngleDeg + 90f;

            elbowWorld = ComputeJointChild(shoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, upperDegCCW);
            Vector2 forearmVec = handTarget - elbowWorld;
            float lowerWorldAngleDeg = Mathf.Atan2(forearmVec.y, forearmVec.x) * Mathf.Rad2Deg;
            lowerDegCCW = lowerWorldAngleDeg + 90f;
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
                    name = $"Enemy_SMG_Idle_{i}",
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
