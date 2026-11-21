using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 64x64 pixel-art generator for Enemy_Baton (Slum Baton Enemy).
    /// Outputs 12 vertically aligned (0-deg) 64x64 part PNGs, a 2-frame 128x64 breathing Idle sheet,
    /// and a 4x Nearest-Neighbor inspection sheet (preview_baton_parts_and_idle_v1.png).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonPartsGenerator
    {
        private const int FrameSize = 64;
        private const int IdleFrameCount = 2;
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string IdleSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Idle.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_parts_and_idle_v4.png";

        // Part-local pivot inside each 64x64 vertical (0-deg) PNG (Unity Y-up pixel space).
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 37.0f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(26.5f, 34.5f); // Camera-facing left/back shoulder
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(36.0f, 35.0f);  // Forward/right edge shoulder
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.0f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 35.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 35.0f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 BatonLocalGrip = new Vector2(31.5f, 39.5f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.25f, 37.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        // Locked Slum Baton Enemy 3/4 Palette
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);      // #141215

        // Head: charcoal knit beanie + 4px exposed eye/brow skin + inverted-triangle burgundy bandana
        private static readonly Color32 ColBeanieDark = new Color32(0x1B, 0x1D, 0x24, 0xFF);
        private static readonly Color32 ColBeanieBase = new Color32(0x25, 0x28, 0x30, 0xFF);   // #252830
        private static readonly Color32 ColBeanieHi = new Color32(0x3B, 0x40, 0x4C, 0xFF);     // #3B404C
        private static readonly Color32 ColBandanaDark = new Color32(0x3D, 0x16, 0x1A, 0xFF);  // #3D161A
        private static readonly Color32 ColBandanaBase = new Color32(0x5E, 0x23, 0x28, 0xFF);  // #5E2328
        private static readonly Color32 ColBandanaHi = new Color32(0x7A, 0x2E, 0x35, 0xFF);    // #7A2E35
        private static readonly Color32 ColSkinBase = new Color32(0xD9, 0xA0, 0x77, 0xFF);     // #D9A077
        private static readonly Color32 ColSkinShadow = new Color32(0xB0, 0x7A, 0x54, 0xFF);   // #B07A54
        private static readonly Color32 ColSkinHi = new Color32(0xEB, 0xB8, 0x92, 0xFF);
        private static readonly Color32 ColEyeWhite = new Color32(0xE8, 0xE6, 0xEE, 0xFF);

        // Torso: wide 3/4 olive-charcoal stab-proof armor plate + 2 straps + L/R buckle pairs
        private static readonly Color32 ColArmorDark = new Color32(0x24, 0x29, 0x23, 0xFF);    // #242923
        private static readonly Color32 ColArmorBase = new Color32(0x3A, 0x42, 0x39, 0xFF);    // #3A4239
        private static readonly Color32 ColArmorHi = new Color32(0x50, 0x5A, 0x4E, 0xFF);      // #505A4E
        private static readonly Color32 ColStrapLeather = new Color32(0x3A, 0x2E, 0x25, 0xFF); // #3A2E25
        private static readonly Color32 ColBuckleSilver = new Color32(0x94, 0xA3, 0xB8, 0xFF); // #94A3B8

        // Arms: dark rolled-up sleeve + bare forearm + fingerless gloves
        private static readonly Color32 ColSleeveBase = new Color32(0x25, 0x29, 0x26, 0xFF);   // #252926
        private static readonly Color32 ColSleeveDark = new Color32(0x19, 0x1C, 0x1A, 0xFF);
        private static readonly Color32 ColSleeveHi = new Color32(0x36, 0x3C, 0x37, 0xFF);
        private static readonly Color32 ColGloveBase = new Color32(0x2D, 0x31, 0x38, 0xFF);    // #2D3138
        private static readonly Color32 ColGloveDark = new Color32(0x1E, 0x21, 0x26, 0xFF);

        // Legs: cargo pants + rounded gray knee pads + worn slum work boots
        private static readonly Color32 ColPantsFront = new Color32(0x2B, 0x30, 0x2C, 0xFF);   // #2B302C
        private static readonly Color32 ColPantsFrontSh = new Color32(0x1E, 0x22, 0x1F, 0xFF); // #1E221F
        private static readonly Color32 ColPantsFrontHi = new Color32(0x3B, 0x41, 0x3C, 0xFF);
        private static readonly Color32 ColPantsBack = new Color32(0x1F, 0x23, 0x20, 0xFF);
        private static readonly Color32 ColPantsBackSh = new Color32(0x15, 0x18, 0x16, 0xFF);
        private static readonly Color32 ColPadBase = new Color32(0x38, 0x3E, 0x47, 0xFF);      // #383E47
        private static readonly Color32 ColPadHi = new Color32(0x52, 0x5B, 0x66, 0xFF);        // #525B66
        private static readonly Color32 ColBootUpper = new Color32(0x4D, 0x49, 0x44, 0xFF);    // #4D4944
        private static readonly Color32 ColBootUpperBack = new Color32(0x3B, 0x38, 0x34, 0xFF);
        private static readonly Color32 ColBootSole = new Color32(0x25, 0x24, 0x22, 0xFF);     // #252422

        // Weapon: 16px tape-wrapped iron pipe baton + silver metal tip
        private static readonly Color32 ColPipeBody = new Color32(0x2B, 0x30, 0x3A, 0xFF);     // #2B303A
        private static readonly Color32 ColPipeHi = new Color32(0x64, 0x74, 0x8B, 0xFF);       // #64748B
        private static readonly Color32 ColPipeTape = new Color32(0x8C, 0x92, 0x9C, 0xFF);     // #8C929C
        private static readonly Color32 ColPipeTapeSh = new Color32(0x5D, 0x63, 0x6C, 0xFF);
        private static readonly Color32 ColPipeTip = new Color32(0xCB, 0xD5, 0xE1, 0xFF);      // #CBD5E1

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

        [MenuItem("Crow/Sprites/Generate Enemy Baton Parts & Idle Sheet")]
        public static void Generate()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            ResetDirectory(PartsRelDir, absPartsDir);

            List<PartSpec> specs = new List<PartSpec>
            {
                BuildHead(absPartsDir),
                BuildTorso(absPartsDir),
                BuildPelvis(absPartsDir),
                BuildArmUpper(absPartsDir, "04_Arm_R_Upper.png", "04_RU", isFront: true),
                BuildArmLower(absPartsDir, "05_Arm_R_Lower.png", "05_RL", isFront: true),
                BuildArmUpper(absPartsDir, "06_Arm_L_Upper.png", "06_LU", isFront: false),
                BuildArmLower(absPartsDir, "07_Arm_L_Lower.png", "07_LL", isFront: false),
                BuildBaton(absPartsDir),
                BuildLegThigh(absPartsDir, "09_Leg_Front_Thigh.png", "09_FT", isFront: true),
                BuildLegCalf(absPartsDir, "10_Leg_Front_Calf.png", "10_FC", isFront: true),
                BuildLegThigh(absPartsDir, "11_Leg_Back_Thigh.png", "11_BT", isFront: false),
                BuildLegCalf(absPartsDir, "12_Leg_Back_Calf.png", "12_BC", isFront: false)
            };

            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
            foreach (PartSpec s in specs)
            {
                ConfigureSinglePartImporter($"{PartsRelDir}/{s.FileName}");
            }
            AssetDatabase.SaveAssets();

            // Reload all 12 64x64 PNGs strictly from disk before assembling Idle sheet
            Texture2D[] diskParts = new Texture2D[specs.Count];
            for (int i = 0; i < specs.Count; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, specs[i].FileName));
            }

            // Assemble 2-frame Idle sheet (128x64: F1 Standing Ready / F2 1px Breath Inhale)
            Color32[] idleSheetPx = new Color32[FrameSize * IdleFrameCount * FrameSize];
            string f1Metrics = AssembleIdleFrame(diskParts, isBreathDown: false, out Color32[] f1Buf);
            string f2Metrics = AssembleIdleFrame(diskParts, isBreathDown: true, out Color32[] f2Buf);
            BlitFrame(f1Buf, idleSheetPx, 0, FrameSize * IdleFrameCount);
            BlitFrame(f2Buf, idleSheetPx, FrameSize, FrameSize * IdleFrameCount);

            SavePng(idleSheetPx, FrameSize * IdleFrameCount, FrameSize, ToAbsolutePath(IdleSheetRelPath));
            AssetDatabase.ImportAsset(IdleSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureIdleSheetImporter(IdleSheetRelPath);

            // Render 4x Nearest-Neighbor inspection sheet
            BuildPreviewSheet(f1Buf, f2Buf, diskParts, specs);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyBatonPartsGenerator] Generated 12 vertical 64x64 parts + Idle sheet -> {IdleSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"F1(Stand): {f1Metrics}\nF2(Breath): {f2Metrics} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        // =====================================================================
        // 01_Head: Slum Knit Beanie + Eye slit + Full Lower-Face Bandana (0-deg)
        // =====================================================================
        private static PartSpec BuildHead(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // 3/4 Quarter-view Head (compact neck: bottom outline at y=27 -> y=28..39 interior, top outline at y=40)
            for (int y = 28; y <= 39; y++)
            {
                int xLo = 28;
                int xHi = 35;

                if (y == 39) { xLo = 30; xHi = 33; }          // Rounded beanie crown top
                else if (y == 38) { xLo = 29; xHi = 34; }     // Upper beanie
                else if (y == 37) { xLo = 28; xHi = 35; }     // Beanie body
                else if (y == 36) { xLo = 28; xHi = 35; }     // Beanie slouch band
                else if (y == 35) { xLo = 28; xHi = 35; }     // Beanie ribbed cuff brow
                else if (y == 34) { xLo = 28; xHi = 35; }     // Exposed forehead skin + back beanie cuff (row 4/4)
                else if (y == 33) { xLo = 28; xHi = 35; }     // Eyebrow ridge (row 3/4)
                else if (y == 32) { xLo = 28; xHi = 35; }     // Both 3/4 eyes + nose bridge (row 2/4)
                else if (y == 31) { xLo = 29; xHi = 35; }     // Cheekbones + smooth 3/4 nose bridge (row 1/4)
                else if (y == 30) { xLo = 29; xHi = 35; }     // Inverted-triangle bandana top edge (nose-down)
                else if (y == 29) { xLo = 30; xHi = 34; }     // Bandana narrowing + jaw
                else if (y == 28) { xLo = 30; xHi = 33; }     // Compact bandana chin tip + 1px throat base (-2px shorter neck)

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;

                    if (y >= 35)
                    {
                        // Knit beanie (#252830 base, #3B404C ribbed highlight, #1B1D24 shadow)
                        if (y == 35 && x >= 29 && x <= 34 && (x % 2 == 1))
                            cols[x, y] = ColBeanieHi;
                        else if (y >= 37 && x >= 31 && x <= 34)
                            cols[x, y] = ColBeanieHi;
                        else if (x <= 28)
                            cols[x, y] = ColBeanieDark;
                        else
                            cols[x, y] = ColBeanieBase;
                    }
                    else if (y >= 31)
                    {
                        // Exposed 4px high skin (#D9A077 / #B07A54): forehead, brows & BOTH 3/4 eyes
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
                            cols[x, y] = (x >= 32 && x <= 34) ? ColSkinHi : ColSkinBase;
                        }
                        else if (y == 33)
                        {
                            if (x == 31 || x == 32 || x == 35)
                                cols[x, y] = ColSkinShadow;
                            else
                                cols[x, y] = ColSkinBase;
                        }
                        else if (y == 32)
                        {
                            if (x == 32 || x == 35)
                                cols[x, y] = ColOutline;
                            else if (x == 31)
                                cols[x, y] = ColEyeWhite;
                            else if (x == 34)
                                cols[x, y] = ColSkinHi;
                            else
                                cols[x, y] = ColSkinBase;
                        }
                        else
                        {
                            if (x == 35)
                                cols[x, y] = ColSkinShadow;
                            else if (x == 34 || x == 33)
                                cols[x, y] = ColSkinHi;
                            else
                                cols[x, y] = ColSkinBase;
                        }
                    }
                    else
                    {
                        // Inverted-triangle burgundy bandana from nose-down to chin (#5E2328 / #7A2E35 / #3D161A)
                        bool inTriangle =
                            (y == 30 && x >= 30) ||
                            (y == 29 && x >= 30) ||
                            (y == 28 && x >= 31);

                        if (!inTriangle)
                        {
                            cols[x, y] = (y == 30) ? ColBandanaDark : ColSkinShadow;
                        }
                        else if ((y == 30 && x >= 34) || (y == 29 && x >= 33))
                        {
                            cols[x, y] = ColBandanaHi;
                        }
                        else if (x == 30 || y == 28)
                        {
                            cols[x, y] = ColBandanaDark;
                        }
                        else
                        {
                            cols[x, y] = ColBandanaBase;
                        }
                    }
                }
            }

            // 1~2px beanie slouch knot / fold silhouette at the back-left of the beanie
            mask[27, 36] = true; cols[27, 36] = ColBeanieDark;
            mask[27, 37] = true; cols[27, 37] = ColBeanieBase;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "01_Head.png"));
            return new PartSpec { FileName = "01_Head.png", ShortLabel = "01" };
        }

        // =====================================================================
        // 02_Torso: Wide 3/4 Open Olive-Charcoal Stab-Proof Vest + 2 Straps + L/R Buckle Pairs
        // =====================================================================
        private static PartSpec BuildTorso(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Waist hem at y=23 outline -> interior y=24..37 (14 interior rows)
            // Broad 3/4 front-opened chest plate: 9..10px wide (x=27..36)
            for (int y = 24; y <= 37; y++)
            {
                int xLo = (y <= 25) ? 28 : 27;
                int xHi = (y <= 25) ? 35 : 36;
                if (y == 37) { xLo = 29; xHi = 34; }

                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;

                    // Top shoulder collar & undershirt peek
                    if (y == 37)
                    {
                        cols[x, y] = (x == 31 || x == 32) ? ColArmorDark : ColSleeveBase;
                        continue;
                    }

                    // 2 Horizontal Leather Fixing Straps (y=33 upper chest, y=28 lower chest) + L/R Silver Buckle Pairs
                    if (y == 33 || y == 28)
                    {
                        if (x == 29 || x == 35)
                            cols[x, y] = ColBuckleSilver; // L/R pair of 1px silver buckles (#94A3B8)
                        else if (x == 30 || x == 34)
                            cols[x, y] = ColOutline;      // buckle fastener contrast
                        else
                            cols[x, y] = ColStrapLeather; // #3A2E25 dark leather strap
                        continue;
                    }

                    // Olive-charcoal 3/4 chest armor plate (#3A4239 / #505A4E / #242923)
                    // Center plate seam at x=32..33 splitting camera-left facet and front-right facet
                    if (y == 24 || x == xLo || x == 32 || (y == 32 && x >= 28 && x <= 35) || (y == 27 && x >= 28 && x <= 35))
                    {
                        cols[x, y] = ColArmorDark;
                    }
                    else if (x >= 34 || (y >= 34 && x >= 29 && x <= 31))
                    {
                        cols[x, y] = ColArmorHi;
                    }
                    else
                    {
                        cols[x, y] = ColArmorBase;
                    }
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "02_Torso.png"));
            return new PartSpec { FileName = "02_Torso.png", ShortLabel = "02" };
        }

        // =====================================================================
        // 03_Pelvis: Wide 3/4 Khaki-Charcoal Cargo Hip + Dark Belt
        // =====================================================================
        private static PartSpec BuildPelvis(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Wide 3/4 belt at y=33 (x=27..35), hip y=30..32 (bottom outline y=29)
            for (int x = 27; x <= 35; x++)
            {
                mask[x, 33] = true;
                cols[x, 33] = (x == 31 || x == 32) ? ColBuckleSilver : ColStrapLeather;
            }
            for (int y = 30; y <= 32; y++)
            {
                int xLo = 27;
                int xHi = (y == 32) ? 36 : 35;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (x <= 29 || y == 30) cols[x, y] = ColPantsFrontSh;
                    else if (x >= 34) cols[x, y] = ColPantsFrontHi;
                    else cols[x, y] = ColPantsFront;
                }
            }
            for (int x = 29; x <= 33; x++)
            {
                mask[x, 29] = true;
                cols[x, 29] = ColPantsBackSh;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "03_Pelvis.png"));
            return new PartSpec { FileName = "03_Pelvis.png", ShortLabel = "03" };
        }

        // =====================================================================
        // 04 & 06) Upper Arm: 6px length x 4px thickness Rolled-up Dark Sleeve (#252926)
        // =====================================================================
        private static PartSpec BuildArmUpper(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // 6 interior rows y=30..35, 2px interior x=31..32 -> 4px total width with 1px #141215 outline
            // Shoulder pivot=(31.5,35.5), Elbow pivot=(31.5,29.0)
            for (int y = 30; y <= 35; y++)
            {
                int xLo = (y == 35 && isFront) ? 30 : 31;
                int xHi = 32;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (y == 30)
                    {
                        cols[x, y] = isFront ? ColSleeveHi : ColSleeveBase;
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

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 05 & 07) Lower Arm: 6px length x 3~4px thickness Forearm Skin + Fingerless Glove Fist
        // =====================================================================
        private static PartSpec BuildArmLower(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // 6 interior rows y=29..34 -> Elbow pivot=(31.5,35.0) down to Hand pivot=(31.5,28.5)
            // y=34: rolled sleeve cuff (#252926)
            // y=32..33: bare forearm skin (#D9A077 / #B07A54)
            // y=29..31: fingerless glove fist (#2D3138 + exposed skin knuckles at y=29)
            for (int y = 29; y <= 34; y++)
            {
                for (int x = 31; x <= 32; x++)
                {
                    mask[x, y] = true;

                    if (y == 34)
                    {
                        cols[x, y] = isFront ? (x == 32 ? ColSleeveHi : ColSleeveBase) : ColSleeveDark;
                    }
                    else if (y >= 32)
                    {
                        if (isFront)
                            cols[x, y] = (x == 32) ? ColSkinHi : ColSkinBase;
                        else
                            cols[x, y] = (x == 32) ? ColSkinBase : ColSkinShadow;
                    }
                    else if (y == 31 || (y == 30 && x == 31))
                    {
                        cols[x, y] = isFront ? ColGloveBase : ColGloveDark;
                    }
                    else
                    {
                        // Exposed fingerless glove knuckles (#D9A077 / #B07A54)
                        cols[x, y] = isFront ? ColSkinBase : ColSkinShadow;
                    }
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 08_Baton: 16px Tape-Wrapped Iron Pipe Baton + Silver Tip (Vertical 0-deg Downward)
        // =====================================================================
        private static PartSpec BuildBaton(string absPartsDir)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Exact 16px vertical pipe including top/bottom #141215 caps:
            // Top outline cap: y=42; Interior shaft: y=28..41 (14 interior rows); Bottom outline cap: y=27 -> 42 - 27 + 1 = 16px!
            // Handle bottom/pommel 1px cap at y=41 (#141215), gripped center at y=39..40 (BatonLocalGrip = 31.5, 39.5)
            // Grey tape #8C929C at 2 spots: middle band (y=34..35) and tip-end band (y=30..31)
            // Silver metal tip #CBD5E1 at bottom end (y=28..29)
            for (int y = 28; y <= 41; y++)
            {
                bool isTapeBand = (y == 34 || y == 35 || y == 30 || y == 31);
                for (int x = 31; x <= 32; x++)
                {
                    mask[x, y] = true;
                    if (y == 41 || y == 38)
                    {
                        // Handle pommel cap & grip collar cap (#141215)
                        cols[x, y] = ColOutline;
                    }
                    else if (y <= 29)
                    {
                        // Bright silver metal tip (#CBD5E1 / #94A3B8)
                        cols[x, y] = (x == 32 || y == 28) ? ColPipeTip : ColBuckleSilver;
                    }
                    else if (isTapeBand)
                    {
                        cols[x, y] = (x == 32) ? ColPipeTape : ColPipeTapeSh;
                    }
                    else
                    {
                        // Dark iron pipe #2B303A + vertical metallic highlight #64748B
                        cols[x, y] = (x == 32) ? ColPipeHi : ColPipeBody;
                    }
                }
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, "08_Baton.png"));
            return new PartSpec { FileName = "08_Baton.png", ShortLabel = "08" };
        }

        // =====================================================================
        // 09 & 11) Thighs: Khaki-Charcoal Cargo Pants (Hip y=37.5 -> Knee y=26.5)
        // =====================================================================
        private static PartSpec BuildLegThigh(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // 13 interior rows y=26..38 (X=30..33 upper 4px -> 30..32 knee 3px)
            for (int y = 26; y <= 38; y++)
            {
                int xLo = 30;
                int xHi = y >= 33 ? 33 : 32;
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
                // Side cargo pocket detail
                cols[32, 32] = ColPantsFrontSh;
                cols[33, 33] = ColPantsFrontHi;
                cols[32, 33] = ColPantsFrontHi;
                cols[32, 31] = ColPantsFrontSh;
                cols[31, 30] = ColPantsFrontSh;
            }

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // 10 & 12) Calves + Rounded Knee Pads + Slum High-Top Sneakers / Work Boots
        // =====================================================================
        private static PartSpec BuildLegCalf(string absPartsDir, string fileName, string shortLabel, bool isFront)
        {
            bool[,] mask = new bool[FrameSize, FrameSize];
            Color32[,] cols = new Color32[FrameSize, FrameSize];

            // Calf shaft y=28..41 (Knee pivot at 31.0, 40.5)
            for (int y = 28; y <= 41; y++)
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

            // Rounded Gray Knee Pad (#525B66 hi / #383E47 base / #141215 outline & strap) on BOTH Front & Back knees
            mask[33, 37] = true;
            mask[33, 38] = true;
            mask[33, 39] = true;
            for (int y = 37; y <= 39; y++)
            {
                for (int x = 31; x <= 33; x++)
                {
                    if (y == 37 && x == 33) { mask[x, y] = false; continue; } // rounded top/bottom silhouette
                    cols[x, y] = (y >= 38 && x == 33) || (isFront && y == 39 && x == 32)
                        ? ColPadHi
                        : ColPadBase;
                }
            }
            // Dark knee pad strap across back of knee at y=38
            cols[30, 38] = ColOutline;
            if (isFront) cols[31, 36] = ColPantsFrontSh;

            // Worn Taupe-Gray Slum Work Boot (#4D4944 upper / #252422 sole) on BOTH feet
            for (int y = 25; y <= 28; y++)
            {
                int xLo = 30;
                int xHi = y <= 26 ? 35 : (y == 27 ? 34 : 32);
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (y == 25)
                    {
                        cols[x, y] = ColBootSole; // #252422 work-boot sole
                    }
                    else
                    {
                        cols[x, y] = isFront ? ColBootUpper : ColBootUpperBack; // #4D4944 upper
                    }
                }
            }
            // Boot toe-cap highlight
            cols[34, 26] = ColBootUpper;
            cols[33, 27] = ColBootUpper;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline);
            SavePng(buf, FrameSize, FrameSize, Path.Combine(absPartsDir, fileName));
            return new PartSpec { FileName = fileName, ShortLabel = shortLabel };
        }

        // =====================================================================
        // Standing Idle Assembly (3/4 Quarter-view: Crown = 54px, Ground = Y=0)
        // =====================================================================
        private static string AssembleIdleFrame(Texture2D[] parts, bool isBreathDown, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];
            float breathY = isBreathDown ? -1.0f : 0.0f;

            // Wide 3/4 street stance matching Enemy_Knife proportions & leg separation (elevated so boot soles are never clipped at y=0)
            Vector2 pelvisWorld = new Vector2(31.0f, 29.0f);
            float torsoPitchDeg = isBreathDown ? 2.0f : 0.0f;
            float torsoCCWDeg = -torsoPitchDeg;

            Vector2 waistWorld = pelvisWorld + new Vector2(0f, -1.0f);
            Vector2 torsoPos = waistWorld + new Vector2(0f, breathY);
            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // Back leg (left-rear leg, -X backward stride creating clear 3-4px A-frame gap)
            Vector2 backHipWorld = pelvisWorld + new Vector2(-2.2f, -1.0f);
            float backThighDeg = -15f;
            float backCalfDeg = -5f;
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, backThighDeg);
            BlitRotatedPart(parts[10], buf, ThighLocalHip, backHipWorld, backThighDeg);
            BlitRotatedPart(parts[11], buf, CalfLocalKnee, backKneeWorld, backCalfDeg);

            // Back arm (Left arm descending naturally down along forward +X torso/hip flank: Upper +4, Lower +14)
            float leftUpperDeg = isBreathDown ? 6f : 4f;
            float leftLowerDeg = isBreathDown ? 16f : 14f;
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, leftUpperDeg);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, leftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, leftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // Pelvis
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, 0f);

            // Front leg (right-front leg, +X forward stride with rounded gray knee pad & work boot)
            Vector2 frontHipWorld = pelvisWorld + new Vector2(2.2f, -1.0f);
            float frontThighDeg = 17f;
            float frontCalfDeg = 8f;
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, frontThighDeg);
            BlitRotatedPart(parts[8], buf, ThighLocalHip, frontHipWorld, frontThighDeg);
            BlitRotatedPart(parts[9], buf, CalfLocalKnee, frontKneeWorld, frontCalfDeg);

            // Torso (3/4 open olive-charcoal stab-proof vest)
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // Head (compact neck resting flush on vest collar + beanie slouch knot, 0-deg unrotated)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos) + new Vector2(0.5f, 0f);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // Front right arm (Upper -12, Lower +24 -> wrist at right pelvis/hip) + 16px Baton (+48 deg gripped at handRPos)
            float rightUpperDeg = -12f;
            float rightLowerDeg = isBreathDown ? 26f : 24f;
            float batonDeg = isBreathDown ? 50f : 48f;
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, rightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, rightLowerDeg);
            BlitRotatedPart(parts[7], buf, BatonLocalGrip, rightHandWorld, batonDeg);

            // Front right arm with continuous 1px #141215 separation outline over vest & baton grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, rightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, rightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);
            GroundFrameToY0(buf, out int minX, out int maxX, out int minY, out int maxY);

            outFrame = buf;
            return $"X=[{minX}..{maxX}] Y=[{minY}..{maxY}] W={maxX - minX + 1} H={maxY - minY + 1}";
        }

        // =====================================================================
        // Blit, Transform & Mask Utilities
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
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < FrameSize && ny >= 0 && ny < FrameSize && mask[nx, ny])
                        {
                            buf[y * FrameSize + x] = outlineCol;
                            break;
                        }
                    }
                }
            }

            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (mask[x, y])
                    {
                        Color32 c = cols[x, y];
                        c.a = 255;
                        buf[y * FrameSize + x] = c;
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
                    if (filter == PartFilter.StripOutline && c.r <= 28 && c.g <= 26 && c.b <= 30) continue;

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

        private static void GroundFrameToY0(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY)
        {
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

            if (minY > 0 && minY < FrameSize)
            {
                Color32[] shifted = new Color32[FrameSize * FrameSize];
                for (int y = minY; y < FrameSize; y++)
                {
                    int ny = y - minY;
                    for (int x = 0; x < FrameSize; x++)
                    {
                        shifted[ny * FrameSize + x] = buf[y * FrameSize + x];
                    }
                }
                Array.Copy(shifted, buf, buf.Length);
                maxY -= minY;
                minY = 0;
            }
        }

        // =====================================================================
        // 4x Nearest-Neighbor Inspection Sheet (Top: Idle F1~F2, Bottom: 12 Parts)
        // =====================================================================
        private static void BuildPreviewSheet(Color32[] f1Buf, Color32[] f2Buf, Texture2D[] parts, List<PartSpec> specs)
        {
            // Bottom row: 12 parts, each displaying center 40x64 window at 4x = 160x256 -> total width 1920px.
            const int PartCropW = 40;
            const int PartCropX0 = (FrameSize - PartCropW) / 2; // 12..51
            int cellW = PartCropW * PreviewScale;               // 160
            int rowH = FrameSize * PreviewScale;                // 256
            int dstW = cellW * specs.Count;                     // 1920
            int dstH = rowH * 2;                                // 512

            Color32[] previewPx = new Color32[dstW * dstH];

            // Background checkerboard across both rows
            for (int y = 0; y < dstH; y++)
            {
                bool topRow = y >= rowH;
                for (int x = 0; x < dstW; x++)
                {
                    int colIdx = topRow ? (x / 256) : (x / cellW);
                    bool alt = (((x / 16) + (y / 16)) & 1) == 0;
                    Color32 bg = (colIdx & 1) == 0
                        ? (alt ? new Color32(0x28, 0x2A, 0x34, 0xFF) : new Color32(0x22, 0x24, 0x2D, 0xFF))
                        : (alt ? new Color32(0x2E, 0x30, 0x3C, 0xFF) : new Color32(0x27, 0x29, 0x33, 0xFF));
                    previewPx[y * dstW + x] = bg;
                }
            }

            // Horizontal divider between Top (Idle) row and Bottom (Parts) row
            for (int x = 0; x < dstW; x++)
            {
                previewPx[(rowH - 1) * dstW + x] = new Color32(0x64, 0x6D, 0x82, 0xFF);
                previewPx[rowH * dstW + x] = new Color32(0x64, 0x6D, 0x82, 0xFF);
            }

            // Top row guides: Y=0 green baseline + Y=54 red dashed standing crown line
            for (int y = rowH; y <= rowH + 1; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    previewPx[y * dstW + x] = new Color32(0x2E, 0xD5, 0x73, 0xFF);
                }
            }

            int crownY = rowH + StandingCrownY * PreviewScale;
            for (int y = crownY; y < crownY + 2 && y < dstH; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    if ((x / 8) % 2 == 0)
                    {
                        previewPx[y * dstW + x] = new Color32(0xE8, 0x41, 0x48, 0xC8);
                    }
                }
            }

            // Top row vertical cell separators (F1=0..255, F2=256..511)
            for (int f = 1; f <= 2; f++)
            {
                int sepX = f * FrameSize * PreviewScale;
                for (int y = rowH; y < dstH; y++)
                {
                    previewPx[y * dstW + sepX] = new Color32(0x55, 0x5B, 0x6E, 0xFF);
                }
            }

            // Draw Idle F1 and F2 in Top row (4x Nearest-Neighbor)
            Draw4xRegion(f1Buf, FrameSize, FrameSize, 0, FrameSize, 0, FrameSize, previewPx, dstW, 0, rowH);
            Draw4xRegion(f2Buf, FrameSize, FrameSize, 0, FrameSize, 0, FrameSize, previewPx, dstW, FrameSize * PreviewScale, rowH);
            DrawLabel(previewPx, dstW, dstH, 12, dstH - 28, "F1 IDLE", new Color32(0xF5, 0xF6, 0xFA, 0xFF), 3);
            DrawLabel(previewPx, dstW, dstH, FrameSize * PreviewScale + 12, dstH - 28, "F2 BREATH", new Color32(0xF5, 0xF6, 0xFA, 0xFF), 3);

            // Bottom row: 12 parts with cell borders & part index labels
            for (int i = 0; i < specs.Count; i++)
            {
                int cellX = i * cellW;
                if (i > 0)
                {
                    for (int y = 0; y < rowH; y++)
                    {
                        previewPx[y * dstW + cellX] = new Color32(0x55, 0x5B, 0x6E, 0xFF);
                    }
                }

                Color32[] partPx = parts[i].GetPixels32();
                Draw4xRegion(partPx, FrameSize, FrameSize, PartCropX0, PartCropW, 0, FrameSize, previewPx, dstW, cellX, 0);
                DrawLabel(previewPx, dstW, dstH, cellX + 8, rowH - 26, specs[i].ShortLabel, new Color32(0xFF, 0xD1, 0x66, 0xFF), 2);
            }

            SavePng(previewPx, dstW, dstH, ToAbsolutePath(PreviewRelPath));
        }

        private static void Draw4xRegion(
            Color32[] src, int srcW, int srcH,
            int srcX0, int regionW, int srcY0, int regionH,
            Color32[] dst, int dstW, int dstX0, int dstY0)
        {
            for (int ry = 0; ry < regionH; ry++)
            {
                int sy = srcY0 + ry;
                if (sy < 0 || sy >= srcH) continue;
                for (int rx = 0; rx < regionW; rx++)
                {
                    int sx = srcX0 + rx;
                    if (sx < 0 || sx >= srcW) continue;
                    Color32 c = src[sy * srcW + sx];
                    if (c.a < 128) continue;

                    for (int py = 0; py < PreviewScale; py++)
                    {
                        int dy = dstY0 + ry * PreviewScale + py;
                        for (int px = 0; px < PreviewScale; px++)
                        {
                            int dx = dstX0 + rx * PreviewScale + px;
                            dst[dy * dstW + dx] = c;
                        }
                    }
                }
            }
        }

        // =====================================================================
        // Importers, Disk I/O & Glyph Labels
        // =====================================================================
        private static void ConfigureSinglePartImporter(string assetPath)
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
            EditorUtility.SetDirty(importer);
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

            SpriteMetaData[] metas = new SpriteMetaData[IdleFrameCount];
            for (int i = 0; i < IdleFrameCount; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = $"Enemy_Baton_Idle_{i}",
                    rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                    alignment = (int)SpriteAlignment.BottomCenter,
                    pivot = new Vector2(0.5f, 0f)
                };
            }

#pragma warning disable CS0618
            importer.spritesheet = metas;
#pragma warning restore CS0618
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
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
            File.WriteAllBytes(absPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void ResetDirectory(string relDir, string absDir)
        {
            if (AssetDatabase.IsValidFolder(relDir)) AssetDatabase.DeleteAsset(relDir);
            if (Directory.Exists(absDir)) Directory.Delete(absDir, true);
            Directory.CreateDirectory(absDir);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);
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
                                if (px < 0 || px >= w) continue;
                                buf[py * w + px] = color;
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
                case '0': return new byte[] { 0x0E, 0x11, 0x13, 0x15, 0x19, 0x11, 0x0E };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
                case '3': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x01, 0x11, 0x0E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                case '7': return new byte[] { 0x1F, 0x01, 0x02, 0x04, 0x08, 0x08, 0x08 };
                case '8': return new byte[] { 0x0E, 0x11, 0x11, 0x0E, 0x11, 0x11, 0x0E };
                case '9': return new byte[] { 0x0E, 0x11, 0x11, 0x0F, 0x01, 0x02, 0x0C };
                case 'A': return new byte[] { 0x0E, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'B': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x11, 0x11, 0x1E };
                case 'C': return new byte[] { 0x0E, 0x11, 0x10, 0x10, 0x10, 0x11, 0x0E };
                case 'D': return new byte[] { 0x1E, 0x11, 0x11, 0x11, 0x11, 0x11, 0x1E };
                case 'E': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x1F };
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case 'H': return new byte[] { 0x11, 0x11, 0x11, 0x1F, 0x11, 0x11, 0x11 };
                case 'I': return new byte[] { 0x0E, 0x04, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case 'L': return new byte[] { 0x10, 0x10, 0x10, 0x10, 0x10, 0x10, 0x1F };
                case 'R': return new byte[] { 0x1E, 0x11, 0x11, 0x1E, 0x14, 0x12, 0x11 };
                case 'T': return new byte[] { 0x1F, 0x04, 0x04, 0x04, 0x04, 0x04, 0x04 };
                case 'U': return new byte[] { 0x11, 0x11, 0x11, 0x11, 0x11, 0x11, 0x0E };
                case '_': return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x1F };
                default:  return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
            }
        }
    }
}
