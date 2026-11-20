using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeAlignedPartsGenerator
    {
        private const int BaseSize = 64;
        private const int PartSize = 32;
        private const float PartPPU = 64f;

        private const int PreviewScale = 4;
        private const int PreviewWidth = 1024;
        private const int PreviewHeight = 512;

        private const string BaseSpriteRelPath = "Assets/Sprites/Enemies/Knife/enemy_knife_clean_64.png";
        private const string PartsRelDir = "Assets/Sprites/Enemies/Knife/Parts";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Knife/preview_knife_parts_aligned.png";

        // Palette 100% locked to enemy_knife_clean_64.png
        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);        // #121014
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255);    // #141215

        private static readonly Color32 ColSkinBase = new Color32(212, 161, 132, 255);    // #D4A184
        private static readonly Color32 ColSkinShadow = new Color32(150, 104, 80, 255);   // #966850
        private static readonly Color32 ColSkinHi = new Color32(228, 182, 155, 255);

        private static readonly Color32 ColInnerTee = new Color32(30, 32, 38, 255);       // #1E2026
        private static readonly Color32 ColInnerTeeHi = new Color32(44, 48, 58, 255);
        private static readonly Color32 ColSilverBuckle = new Color32(184, 196, 208, 255);// #B8C4D0
        private static readonly Color32 ColWristTape = new Color32(255, 42, 42, 255);     // #FF2A2A

        private static readonly Color32 ColJacketDark = new Color32(51, 5, 10, 255);      // #33050A
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);     // #5E0F17
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);      // #851A24

        private static readonly Color32 ColPantsDark = new Color32(16, 18, 23, 255);      // #101217
        private static readonly Color32 ColPantsBase = new Color32(25, 28, 36, 255);      // #191C24
        private static readonly Color32 ColPantsHi = new Color32(41, 46, 59, 255);        // #292E3B
        private static readonly Color32 ColBootBase = new Color32(17, 19, 24, 255);       // #111318
        private static readonly Color32 ColBootHi = new Color32(41, 46, 59, 255);

        private static readonly Color32 ColGrip = new Color32(26, 22, 24, 255);           // #1A1618
        private static readonly Color32 ColGuard = new Color32(61, 70, 82, 255);          // #3D4652
        private static readonly Color32 ColBladeMune = new Color32(92, 104, 120, 255);    // #5C6878
        private static readonly Color32 ColBladeSilver = new Color32(200, 212, 224, 255); // #C8D4E0
        private static readonly Color32 ColBladeWhite = new Color32(255, 255, 255, 255);  // #FFFFFF

        private struct PartSpec
        {
            public string FileName;
            public string Label;
        }

        [MenuItem("Tools/CROW/Generate 12 Aligned 0-Deg Parts (Fresh C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string absPartsDir = Path.Combine(projectRoot, PartsRelDir);
            string absBasePath = Path.Combine(projectRoot, BaseSpriteRelPath);

            ResetPartsDirectory(absPartsDir);

            Texture2D origBaseTex = LoadPngBytes(absBasePath);

            var specs = new List<PartSpec>
            {
                BuildAndSaveHead(origBaseTex, absPartsDir),
                BuildAndSaveTorso(absPartsDir),
                BuildAndSavePelvis(absPartsDir),
                BuildAndSaveArmUpper(absPartsDir, "04_Arm_R_Upper.png", "04_ARM_R_UPPER", isFront: true),
                BuildAndSaveArmLower(absPartsDir, "05_Arm_R_Lower.png", "05_ARM_R_LOWER", isFront: true),
                BuildAndSaveArmUpper(absPartsDir, "06_Arm_L_Upper.png", "06_ARM_L_UPPER", isFront: false),
                BuildAndSaveArmLower(absPartsDir, "07_Arm_L_Lower.png", "07_ARM_L_LOWER", isFront: false),
                BuildAndSaveVerticalKnife(absPartsDir),
                BuildAndSaveLegThigh(absPartsDir, "09_Leg_Front_Thigh.png", "09_LEG_FRONT_THIGH", isFront: true),
                BuildAndSaveLegCalf(absPartsDir, "10_Leg_Front_Calf.png", "10_LEG_FRONT_CALF", isFront: true),
                BuildAndSaveLegThigh(absPartsDir, "11_Leg_Back_Thigh.png", "11_LEG_BACK_THIGH", isFront: false),
                BuildAndSaveLegCalf(absPartsDir, "12_Leg_Back_Calf.png", "12_LEG_BACK_CALF", isFront: false)
            };

            AssetDatabase.Refresh();
            foreach (var s in specs)
                ConfigurePartImporter($"{PartsRelDir}/{s.FileName}");
            AssetDatabase.SaveAssets();

            // Zero-shortcut disk verification: reload ALL 12 PNG files exclusively from disk
            var diskTextures = new Texture2D[specs.Count];
            var pairChecks = new List<string>();
            for (int i = 0; i < specs.Count; i++)
            {
                string absPng = Path.Combine(absPartsDir, specs[i].FileName);
                diskTextures[i] = LoadPngBytes(absPng);
                Debug.Log($"[{i + 1:00}] {absPng} | Exists={File.Exists(absPng)} | Size={diskTextures[i].width}x{diskTextures[i].height}");
            }

            // Verify exact 100% left/right silhouette symmetry directly from the disk-reloaded PNGs
            pairChecks.Add($"ArmUpDiff={CountSilhouetteDiff(diskTextures[3], diskTextures[5])}");
            pairChecks.Add($"ArmLoDiff={CountSilhouetteDiff(diskTextures[4], diskTextures[6])}");
            pairChecks.Add($"ThighDiff={CountSilhouetteDiff(diskTextures[8], diskTextures[10])}");
            pairChecks.Add($"CalfDiff={CountSilhouetteDiff(diskTextures[9], diskTextures[11])}");

            string absPreviewPath = Path.Combine(projectRoot, PreviewRelPath);
            BuildAlignedPreviewSheet(specs, diskTextures, origBaseTex, absPreviewPath);

            for (int i = 0; i < diskTextures.Length; i++)
                UnityEngine.Object.DestroyImmediate(diskTextures[i]);
            UnityEngine.Object.DestroyImmediate(origBaseTex);

            AssetDatabase.Refresh();
            ConfigurePreviewImporter(PreviewRelPath);
            AssetDatabase.SaveAssets();

            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated 12 vertical 0-deg parts + preview_knife_parts_aligned | {string.Join(", ", pairChecks)} | SceneDirty={dirty}";
        }

        private static void ResetPartsDirectory(string absPartsDir)
        {
            if (AssetDatabase.IsValidFolder(PartsRelDir))
                AssetDatabase.DeleteAsset(PartsRelDir);
            if (Directory.Exists(absPartsDir))
                Directory.Delete(absPartsDir, recursive: true);
            Directory.CreateDirectory(absPartsDir);
            AssetDatabase.Refresh();
        }

        // =====================================================================
        // 1~3) Head, Torso, Pelvis (Vertical 0-deg)
        // =====================================================================
        private static PartSpec BuildAndSaveHead(Texture2D baseTex, string absDir)
        {
            Color32[] buf64 = new Color32[BaseSize * BaseSize];
            for (int y = 43; y <= 54; y++)
            {
                for (int x = 25; x <= 37; x++)
                {
                    if (y <= 45 && x <= 29) continue;
                    Color32 col = baseTex.GetPixel(x, y);
                    if (col.a > 10)
                    {
                        col.a = 255;
                        buf64[y * BaseSize + x] = col;
                    }
                }
            }
            buf64[45 * BaseSize + 28] = ColSeamOutline;
            buf64[45 * BaseSize + 29] = ColSeamOutline;
            buf64[42 * BaseSize + 30] = ColSeamOutline;
            buf64[42 * BaseSize + 31] = ColSeamOutline;
            buf64[42 * BaseSize + 32] = ColSeamOutline;
            buf64[42 * BaseSize + 33] = ColSeamOutline;

            SaveCentered32From64(buf64, Path.Combine(absDir, "01_Head.png"));
            return new PartSpec { FileName = "01_Head.png", Label = "01_HEAD" };
        }

        private static PartSpec BuildAndSaveTorso(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            for (int y = 28; y <= 43; y++)
            {
                int leftX = y <= 29 ? 28 : (y <= 34 ? 27 : (y <= 40 ? 26 : (y == 41 ? 27 : 28)));
                int rightX = y <= 28 ? 35 : (y <= 33 ? 35 : (y <= 39 ? 36 : (y <= 41 ? 35 : 33)));
                if (y == 43) { leftX = 28; rightX = 32; }

                for (int x = leftX; x <= rightX; x++)
                {
                    mask[x, y] = true;

                    bool inInnerTee = (y >= 34 && y <= 42 && (x == 32 || x == 33 || (y >= 37 && y <= 40 && x == 34))) ||
                                      (y >= 28 && y <= 33 && (x == 33 || (y >= 31 && x == 32)));
                    if (inInnerTee)
                        cols[x, y] = (y >= 36 && x == 33) ? ColInnerTeeHi : ColInnerTee;
                    else if (x == leftX || (y >= 31 && x == 31) || (y <= 30 && x == 32) || y == 28)
                        cols[x, y] = ColJacketDark;
                    else if (x == rightX || (y >= 38 && x <= leftX + 3) || (y >= 36 && x >= rightX - 1))
                        cols[x, y] = ColJacketHi;
                    else
                        cols[x, y] = ColJacketBase;
                }
            }

            mask[27, 44] = true; cols[27, 44] = ColJacketDark;
            mask[28, 44] = true; cols[28, 44] = ColJacketHi;
            mask[29, 44] = true; cols[29, 44] = ColJacketBase;
            mask[28, 45] = true; cols[28, 45] = ColJacketHi;
            mask[34, 42] = true; cols[34, 42] = ColJacketHi;

            Color32[] buf64 = CommitMaskTo64(mask, cols, ColSeamOutline, minY: 27, maxY: 46);
            SaveCentered32From64(buf64, Path.Combine(absDir, "02_Torso.png"));
            return new PartSpec { FileName = "02_Torso.png", Label = "02_TORSO" };
        }

        private static PartSpec BuildAndSavePelvis(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            for (int x = 28; x <= 35; x++)
            {
                mask[x, 27] = true;
                cols[x, 27] = (x == 31 || x == 32) ? ColSilverBuckle : ColBootBase;
            }
            for (int y = 24; y <= 26; y++)
            {
                int lx = y == 26 ? 27 : 28;
                int rx = y == 26 ? 35 : 34;
                for (int x = lx; x <= rx; x++)
                {
                    mask[x, y] = true;
                    if (x <= 31 && y <= 25) cols[x, y] = ColPantsDark;
                    else if (x >= 33) cols[x, y] = ColPantsHi;
                    else cols[x, y] = ColPantsBase;
                }
            }
            for (int x = 29; x <= 32; x++)
            {
                mask[x, 23] = true;
                cols[x, 23] = ColPantsDark;
            }

            Color32[] buf64 = CommitMaskTo64(mask, cols, ColOutline, minY: 22, maxY: 28);
            SaveCentered32From64(buf64, Path.Combine(absDir, "03_Pelvis.png"));
            return new PartSpec { FileName = "03_Pelvis.png", Label = "03_PELVIS" };
        }

        // =====================================================================
        // 4 & 6) Strictly Vertical (0-deg) Upper Arms (Identical R/L Silhouette)
        // =====================================================================
        private static PartSpec BuildAndSaveArmUpper(string absDir, string fileName, string label, bool isFront)
        {
            bool[,] mask = new bool[PartSize, PartSize];
            Color32[,] cols = new Color32[PartSize, PartSize];

            // Vertical axis centered cleanly at X=15..16, Y=12..19 (8 interior rows + closed outline y=11,20 -> 10px tall)
            for (int y = 12; y <= 19; y++)
            {
                int xLo = y >= 17 ? 14 : 15; // rounded shoulder top 3px wide (14..16), tapering smoothly to 2px elbow (15..16)
                int xHi = 16;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = x == xHi ? ColJacketHi : (x == xLo && y >= 17 ? ColJacketBase : ColJacketBase);
                    else
                        cols[x, y] = x == xHi ? ColJacketBase : ColJacketDark;
                }
            }

            SaveMasked32(mask, cols, ColSeamOutline, Path.Combine(absDir, fileName));
            return new PartSpec { FileName = fileName, Label = label };
        }

        // =====================================================================
        // 5 & 7) Strictly Vertical (0-deg) Lower Arms + 2px #FF2A2A + Fist (Identical R/L Silhouette)
        // =====================================================================
        private static PartSpec BuildAndSaveArmLower(string absDir, string fileName, string label, bool isFront)
        {
            bool[,] mask = new bool[PartSize, PartSize];
            Color32[,] cols = new Color32[PartSize, PartSize];

            // Vertical sleeve Y=14..19 (6 interior rows, X=15..16) + 2px #FF2A2A Wrist Tape (Y=13) + 2x2 Fist (Y=11..12)
            for (int y = 14; y <= 19; y++)
            {
                for (int x = 15; x <= 16; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = x == 16 ? ColJacketHi : ColJacketBase;
                    else
                        cols[x, y] = x == 16 ? ColJacketBase : ColJacketDark;
                }
            }

            mask[15, 13] = true; cols[15, 13] = ColWristTape;
            mask[16, 13] = true; cols[16, 13] = ColWristTape;

            mask[15, 12] = true; cols[15, 12] = isFront ? ColSkinBase : ColSkinShadow;
            mask[16, 12] = true; cols[16, 12] = isFront ? ColSkinHi : ColSkinBase;
            mask[15, 11] = true; cols[15, 11] = ColSkinShadow;
            mask[16, 11] = true; cols[16, 11] = isFront ? ColSkinBase : ColSkinShadow;

            SaveMasked32(mask, cols, ColSeamOutline, Path.Combine(absDir, fileName));
            return new PartSpec { FileName = fileName, Label = label };
        }

        // =====================================================================
        // 8) Strictly Vertical (0-deg straight downward) 12px Sashimi Knife
        // =====================================================================
        private static PartSpec BuildAndSaveVerticalKnife(string absDir)
        {
            Color32[] px = new Color32[PartSize * PartSize];

            // Vertical straight centerline inside 32x32: Handle (y=23..22) -> Crossguard (y=21) -> 12px Blade (y=20..9)
            px[23 * PartSize + 15] = ColGrip;
            px[22 * PartSize + 15] = ColGrip;

            px[21 * PartSize + 14] = ColGuard;
            px[21 * PartSize + 15] = ColGuard;
            px[21 * PartSize + 16] = ColGuard;

            // 12px razor-straight vertical blade pointing strictly down (0 deg)
            for (int y = 20; y >= 9; y--)
            {
                if (y >= 15)
                {
                    px[y * PartSize + 15] = ColBladeMune;
                    px[y * PartSize + 16] = ColBladeWhite;
                }
                else if (y >= 12)
                {
                    px[y * PartSize + 15] = ColBladeSilver;
                    px[y * PartSize + 16] = ColBladeWhite;
                }
                else if (y == 11)
                {
                    px[y * PartSize + 16] = ColBladeSilver;
                }
                else
                {
                    // Razor sharp 1px tip (y=10..9)
                    px[y * PartSize + 16] = ColBladeWhite;
                }
            }

            WritePng32(px, Path.Combine(absDir, "08_Knife.png"));
            return new PartSpec { FileName = "08_Knife.png", Label = "08_KNIFE" };
        }

        // =====================================================================
        // 9 & 11) Strictly Vertical (0-deg) Thighs (Identical Front/Back Silhouette)
        // =====================================================================
        private static PartSpec BuildAndSaveLegThigh(string absDir, string fileName, string label, bool isFront)
        {
            bool[,] mask = new bool[PartSize, PartSize];
            Color32[,] cols = new Color32[PartSize, PartSize];

            // Vertical Hip-to-Knee (Y=10..21 interior 12px, X=14..17 upper hip 4px -> X=14..16 knee 3px, closed #121014 outline Y=9..22)
            for (int y = 10; y <= 21; y++)
            {
                int xLo = 14;
                int xHi = y >= 16 ? 17 : 16;
                for (int x = xLo; x <= xHi; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = (x >= xHi) ? ColPantsHi : ColPantsBase;
                    else
                        cols[x, y] = (x >= xHi) ? ColPantsBase : ColPantsDark;
                }
            }

            if (isFront)
            {
                // Side cargo pocket detail (#101217 shadow fold + #292E3B rim) on front thigh
                cols[16, 15] = ColPantsDark;
                cols[17, 16] = ColPantsHi;
                cols[16, 16] = ColPantsHi;
                cols[16, 14] = ColPantsDark;
                cols[15, 13] = ColPantsDark;
                cols[16, 12] = ColPantsHi;
            }

            SaveMasked32(mask, cols, ColOutline, Path.Combine(absDir, fileName));
            return new PartSpec { FileName = fileName, Label = label };
        }

        // =====================================================================
        // 10 & 12) Strictly Vertical (0-deg) Calves + Forward Boots (Identical Silhouette)
        // =====================================================================
        private static PartSpec BuildAndSaveLegCalf(string absDir, string fileName, string label, bool isFront)
        {
            bool[,] mask = new bool[PartSize, PartSize];
            Color32[,] cols = new Color32[PartSize, PartSize];

            // Vertical calf aligned at X=14..16, Y=11..22 (12 interior rows)
            for (int y = 11; y <= 22; y++)
            {
                for (int x = 14; x <= 16; x++)
                {
                    mask[x, y] = true;
                    if (isFront)
                        cols[x, y] = (x == 16) ? ColPantsHi : ColPantsBase;
                    else
                        cols[x, y] = (x == 16) ? ColPantsBase : ColPantsDark;
                }
            }
            if (isFront)
            {
                cols[15, 20] = ColPantsDark;
                cols[16, 19] = ColPantsHi;
            }

            // Integrated horizontal forward combat boot (+X toe): X=14..19, Y=8..11 (bottom outline at Y=7)
            for (int y = 8; y <= 11; y++)
            {
                int left = 14;
                int right = y <= 9 ? 19 : (y == 10 ? 18 : 16);
                for (int x = left; x <= right; x++)
                {
                    mask[x, y] = true;
                    cols[x, y] = (isFront && y == 10 && x >= 15 && x <= right - 1) ? ColBootHi : ColBootBase;
                }
            }

            SaveMasked32(mask, cols, ColOutline, Path.Combine(absDir, fileName));
            return new PartSpec { FileName = fileName, Label = label };
        }

        // =====================================================================
        // Shared Mask/PNG Export Helpers
        // =====================================================================
        private static Color32[] CommitMaskTo64(bool[,] mask, Color32[,] cols, Color32 outlineCol, int minY, int maxY)
        {
            Color32[] buf = new Color32[BaseSize * BaseSize];
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = minY; y <= maxY; y++)
                for (int x = 0; x < BaseSize; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < BaseSize && ny >= minY && ny <= maxY && mask[nx, ny])
                        {
                            buf[y * BaseSize + x] = outlineCol;
                            break;
                        }
                    }
                }

            for (int y = minY; y <= maxY; y++)
                for (int x = 0; x < BaseSize; x++)
                    if (mask[x, y]) buf[y * BaseSize + x] = cols[x, y];

            return buf;
        }

        private static void SaveCentered32From64(Color32[] buf64, string absPath)
        {
            int minX = BaseSize, minY = BaseSize, maxX = -1, maxY = -1;
            for (int y = 0; y < BaseSize; y++)
                for (int x = 0; x < BaseSize; x++)
                    if (buf64[y * BaseSize + x].a > 0)
                    {
                        if (x < minX) minX = x; if (y < minY) minY = y;
                        if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                    }

            int bw = maxX - minX + 1;
            int bh = maxY - minY + 1;
            int offX = (PartSize - bw) / 2 - minX;
            int offY = (PartSize - bh) / 2 - minY;

            Color32[] partPx = new Color32[PartSize * PartSize];
            for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    Color32 col = buf64[y * BaseSize + x];
                    if (col.a > 0)
                    {
                        int dx = x + offX;
                        int dy = y + offY;
                        if (dx >= 0 && dx < PartSize && dy >= 0 && dy < PartSize)
                            partPx[dy * PartSize + dx] = col;
                    }
                }

            WritePng32(partPx, absPath);
        }

        private static void SaveMasked32(bool[,] mask, Color32[,] cols, Color32 outlineCol, string absPath)
        {
            Color32[] px = new Color32[PartSize * PartSize];
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 0; y < PartSize; y++)
                for (int x = 0; x < PartSize; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < PartSize && ny >= 0 && ny < PartSize && mask[nx, ny])
                        {
                            px[y * PartSize + x] = outlineCol;
                            break;
                        }
                    }
                }

            for (int y = 0; y < PartSize; y++)
                for (int x = 0; x < PartSize; x++)
                    if (mask[x, y]) px[y * PartSize + x] = cols[x, y];

            WritePng32(px, absPath);
        }

        private static void WritePng32(Color32[] px, string absPath)
        {
            var tex = new Texture2D(PartSize, PartSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.SetPixels32(px);
            tex.Apply();
            File.WriteAllBytes(absPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static int CountSilhouetteDiff(Texture2D a, Texture2D b)
        {
            Color32[] pa = a.GetPixels32();
            Color32[] pb = b.GetPixels32();
            int diff = 0;
            for (int i = 0; i < pa.Length && i < pb.Length; i++)
                if ((pa[i].a > 10) != (pb[i].a > 10)) diff++;
            return diff;
        }

        // =====================================================================
        // Disk-Reloaded Verification Sheet (1024x512, Left 4x3 Grid, Right Standing Assembly vs Original)
        // Builds preview strictly from diskTextures[] loaded via File.ReadAllBytes
        // =====================================================================
        private static void BuildAlignedPreviewSheet(List<PartSpec> specs, Texture2D[] diskTextures,
            Texture2D origBaseTex, string absPreviewPath)
        {
            var previewTex = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(26, 30, 40, 255);
            Color32 bgB = new Color32(34, 39, 50, 255);
            Color32 rightBgA = new Color32(22, 26, 36, 255);
            Color32 rightBgB = new Color32(29, 34, 46, 255);
            Color32 gridLine = new Color32(72, 84, 108, 255);
            Color32 splitLine = new Color32(120, 138, 175, 255);
            Color32 labelCol = new Color32(255, 165, 130, 255);
            Color32 checkCol = new Color32(110, 235, 255, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crownLine = new Color32(255, 105, 105, 200);

            const int leftPaneW = 684; // 4 cols x 171px
            const int cols = 4;
            const int rows = 3;
            int cellW = leftPaneW / cols;     // 171
            int cellH = PreviewHeight / rows; // 170

            const int assemblyBaseY = 128;
            int crownPreviewY = assemblyBaseY + 54 * PreviewScale + (PreviewScale - 1);

            for (int y = 0; y < PreviewHeight; y++)
            {
                for (int x = 0; x < PreviewWidth; x++)
                {
                    bool inRight = x >= leftPaneW;
                    Color32 col = inRight
                        ? ((((x / 16) + (y / 16)) % 2 == 0) ? rightBgA : rightBgB)
                        : ((((x / 16) + (y / 16)) % 2 == 0) ? bgA : bgB);

                    if (!inRight)
                    {
                        if (x > 0 && x % cellW == 0) col = gridLine;
                        if (y == cellH || y == cellH * 2) col = gridLine;
                    }
                    else
                    {
                        if (y == assemblyBaseY || y == assemblyBaseY - 1) col = groundLine;
                        if (y == crownPreviewY && (x / 8) % 2 == 0) col = crownLine;
                    }

                    if (x == leftPaneW || x == leftPaneW + 1) col = splitLine;
                    previewTex.SetPixel(x, y, col);
                }
            }

            // Left 4x3 Grid: all 12 vertical 0-deg PNGs loaded directly from disk
            for (int i = 0; i < specs.Count; i++)
            {
                int r = i / cols;
                int cIdx = i % cols;
                int cellLeft = cIdx * cellW;
                int cellTop = PreviewHeight - r * cellH;
                int cellBot = cellTop - cellH;

                DrawPixelText(previewTex, cellLeft + 8, cellTop - 10, specs[i].Label, 2, labelCol);

                Texture2D partTex = diskTextures[i];
                if (GetOpaqueBounds(partTex, out int pMinX, out int pMinY, out int pMaxX, out int pMaxY))
                {
                    int bw = (pMaxX - pMinX + 1) * PreviewScale;
                    int bh = (pMaxY - pMinY + 1) * PreviewScale;
                    int drawLeft = cellLeft + (cellW - bw) / 2;
                    int drawBot = cellBot + ((cellH - 28) - bh) / 2;
                    StampTextureSub4x(previewTex, partTex, pMinX, pMinY, pMaxX, pMaxY, drawLeft, drawBot);
                }
            }

            // Right Side-by-Side Comparison: ASSEMBLED ALIGNED (0-deg vertical joint assembly from 12 files) vs ORIGINAL
            Texture2D assembledTex = AssembleVerticalStandingFrom12DiskPngs(diskTextures);

            DrawPixelText(previewTex, leftPaneW + 22, PreviewHeight - 12, "ASSEMBLED ALIGNED", 2, checkCol);
            DrawPixelText(previewTex, leftPaneW + 244, PreviewHeight - 12, "ORIGINAL", 2, labelCol);

            StampFull64Texture4x(previewTex, assembledTex, leftPaneW - 14, assemblyBaseY);
            StampFull64Texture4x(previewTex, origBaseTex, leftPaneW + 148, assemblyBaseY);

            UnityEngine.Object.DestroyImmediate(assembledTex);

            previewTex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, previewTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(previewTex);
        }

        private static Texture2D AssembleVerticalStandingFrom12DiskPngs(Texture2D[] t)
        {
            // Assemble strictly by joint-snapping the 12 disk-loaded 0-deg vertical PNGs into a neutral vertical standing pose
            // indices: 0=Head, 1=Torso, 2=Pelvis, 3=ArmRUp, 4=ArmRLo, 5=ArmLUp, 6=ArmLLo, 7=Knife, 8=LegFThigh, 9=LegFCalf, 10=LegBThigh, 11=LegBCalf
            Color32[] canvas = new Color32[BaseSize * BaseSize];

            // Calves grounded flat at Y=0: boot bottom outline in 10/12 sits at local y=7 -> dy = -7 puts sole squarely at Y=0!
            int calfBaseOffsetY = -7;

            // Back leg (left of pelvis): local calf center X=15 placed at world X=29 (ox=+14)
            StampPng(canvas, t[11], 14, calfBaseOffsetY);      // 12_Leg_Back_Calf (Y=0..16)
            StampPng(canvas, t[10], 14, 5);                    // 11_Leg_Back_Thigh (local bottom outline 9 -> Y=14, top outline 22 -> Y=27)

            // Front leg (right of pelvis): local calf center X=15 placed at world X=33 (ox=+18)
            StampPng(canvas, t[9], 18, calfBaseOffsetY);       // 10_Leg_Front_Calf (Y=0..16)
            StampPng(canvas, t[8], 18, 5);                     // 09_Leg_Front_Thigh (Y=14..27)

            // Pelvis (world Y=22..28 -> local Y=12..18 -> oy=+10) & Torso (world Y=27..46 -> local Y=6..25 -> oy=+21)
            StampPng(canvas, t[1], 16, 21);                    // 02_Torso
            StampPng(canvas, t[2], 16, 10);                    // 03_Pelvis (belt aligns squarely at Y=27!)

            // Back arm (hung vertically 0-deg behind shoulder X=26 -> ox=11; Lower before Upper so elbow seam is seamless)
            StampPng(canvas, t[6], 11, 13);                    // 07_Arm_L_Lower
            StampPng(canvas, t[5], 11, 21);                    // 06_Arm_L_Upper

            // Head (world X=31.5, Y=42..54 -> ox=15, oy=33)
            StampPng(canvas, t[0], 15, 33);                    // 01_Head

            // Vertical Knife (held at front fist X=36 -> ox=20, handle y=23..22 sits inside fist Y=24..25)
            StampPng(canvas, t[7], 20, 2);                     // 08_Knife (local Y=9..23 -> world Y=11..25)

            // Front arm (hung vertically 0-deg along front shoulder X=35 -> ox=20; Lower before Upper so elbow overlaps cleanly)
            StampPng(canvas, t[4], 20, 13);                    // 05_Arm_R_Lower (world Y=23..33, fist wraps knife grip)
            StampPng(canvas, t[3], 20, 21);                    // 04_Arm_R_Upper (world Y=32..41)

            var tex = new Texture2D(BaseSize, BaseSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.SetPixels32(canvas);
            tex.Apply();
            return tex;
        }

        private static void StampPng(Color32[] dst, Texture2D src, int ox, int oy)
        {
            for (int sy = 0; sy < src.height; sy++)
            {
                int dy = sy + oy;
                if (dy < 0 || dy >= BaseSize) continue;
                for (int sx = 0; sx < src.width; sx++)
                {
                    int dx = sx + ox;
                    if (dx < 0 || dx >= BaseSize) continue;
                    Color32 p = src.GetPixel(sx, sy);
                    if (p.a > 10)
                    {
                        p.a = 255;
                        dst[dy * BaseSize + dx] = p;
                    }
                }
            }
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

        private static void StampTextureSub4x(Texture2D dst, Texture2D src, int minX, int minY, int maxX, int maxY, int dstLeft, int dstBot)
        {
            for (int sy = minY; sy <= maxY; sy++)
                for (int sx = minX; sx <= maxX; sx++)
                {
                    Color32 c = src.GetPixel(sx, sy);
                    if (c.a <= 10) continue;
                    c.a = 255;
                    int bx = dstLeft + (sx - minX) * PreviewScale;
                    int by = dstBot + (sy - minY) * PreviewScale;
                    for (int oy = 0; oy < PreviewScale; oy++)
                        for (int ox = 0; ox < PreviewScale; ox++)
                            dst.SetPixel(bx + ox, by + oy, c);
                }
        }

        private static void StampFull64Texture4x(Texture2D dst, Texture2D src, int originX, int originY)
        {
            for (int sy = 0; sy < BaseSize; sy++)
                for (int sx = 0; sx < BaseSize; sx++)
                {
                    Color32 c = src.GetPixel(sx, sy);
                    if (c.a <= 10) continue;
                    c.a = 255;
                    int bx = originX + sx * PreviewScale;
                    int by = originY + sy * PreviewScale;
                    for (int oy = 0; oy < PreviewScale; oy++)
                        for (int ox = 0; ox < PreviewScale; ox++)
                            if (bx + ox >= 0 && bx + ox < PreviewWidth && by + oy >= 0 && by + oy < PreviewHeight)
                                dst.SetPixel(bx + ox, by + oy, c);
                }
        }

        private static void DrawPixelText(Texture2D tex, int x0, int yTop, string text, int scale, Color32 col)
        {
            int curX = x0;
            foreach (char ch in text)
            {
                string[] g = GetGlyph3x5(ch);
                for (int r = 0; r < g.Length; r++)
                    for (int c = 0; c < g[r].Length; c++)
                        if (g[r][c] == '1')
                            for (int sy = 0; sy < scale; sy++)
                                for (int sx = 0; sx < scale; sx++)
                                    tex.SetPixel(curX + c * scale + sx, yTop - r * scale - sy, col);
                curX += 4 * scale;
            }
        }

        private static string[] GetGlyph3x5(char ch) => ch switch
        {
            '0' => new[] { "111", "101", "101", "101", "111" },
            '1' => new[] { "010", "110", "010", "010", "111" },
            '2' => new[] { "111", "001", "111", "100", "111" },
            '3' => new[] { "111", "001", "111", "001", "111" },
            '4' => new[] { "101", "101", "111", "001", "001" },
            '5' => new[] { "111", "100", "111", "001", "111" },
            '6' => new[] { "111", "100", "111", "101", "111" },
            '7' => new[] { "111", "001", "001", "010", "010" },
            '8' => new[] { "111", "101", "111", "101", "111" },
            '9' => new[] { "111", "101", "111", "001", "111" },
            'A' => new[] { "010", "101", "111", "101", "101" },
            'B' => new[] { "110", "101", "110", "101", "110" },
            'C' => new[] { "111", "100", "100", "100", "111" },
            'D' => new[] { "110", "101", "101", "101", "110" },
            'E' => new[] { "111", "100", "110", "100", "111" },
            'F' => new[] { "111", "100", "110", "100", "100" },
            'G' => new[] { "111", "100", "101", "101", "111" },
            'H' => new[] { "101", "101", "111", "101", "101" },
            'I' => new[] { "111", "010", "010", "010", "111" },
            'K' => new[] { "101", "101", "110", "101", "101" },
            'L' => new[] { "100", "100", "100", "100", "111" },
            'M' => new[] { "101", "111", "101", "101", "101" },
            'N' => new[] { "101", "111", "111", "101", "101" },
            'O' => new[] { "111", "101", "101", "101", "111" },
            'P' => new[] { "110", "101", "110", "100", "100" },
            'R' => new[] { "110", "101", "110", "101", "101" },
            'S' => new[] { "111", "100", "111", "001", "111" },
            'T' => new[] { "111", "010", "010", "010", "010" },
            'U' => new[] { "101", "101", "101", "101", "111" },
            'V' => new[] { "101", "101", "101", "101", "010" },
            'W' => new[] { "101", "101", "111", "111", "101" },
            'Y' => new[] { "101", "101", "010", "010", "010" },
            '_' => new[] { "000", "000", "000", "000", "111" },
            _   => new[] { "000", "000", "000", "000", "000" }
        };

        private static Texture2D LoadPngBytes(string absPath)
        {
            if (!File.Exists(absPath)) throw new FileNotFoundException($"Missing PNG file: {absPath}");
            byte[] bytes = File.ReadAllBytes(absPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.LoadImage(bytes, false);
            return tex;
        }

        private static void ConfigurePartImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException($"Missing TextureImporter for {assetPath}");

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PartPPU;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.isReadable = true;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.Center;
            settings.spritePivot = new Vector2(0.5f, 0.5f);
            importer.SetTextureSettings(settings);

            importer.SaveAndReimport();
        }

        private static void ConfigurePreviewImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
    }
}
