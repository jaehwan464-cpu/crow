using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeTwelvePartsGenerator
    {
        private const int BaseSize = 64;
        private const int PartSize = 32;
        private const float PartPPU = 64f;

        private const int PreviewScale = 4;
        private const int PreviewWidth = 1024;
        private const int PreviewHeight = 512;

        private const string BaseSpriteRelPath = "Assets/Sprites/Enemies/Knife/enemy_knife_clean_64.png";
        private const string PartsRelDir = "Assets/Sprites/Enemies/Knife/Parts";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Knife/preview_knife_parts_12.png";

        // Exact Palette from enemy_knife_clean_64.png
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

        private struct PartEntry
        {
            public string FileName;
            public string Label;
            public int OriginXIn64;
            public int OriginYIn64;
        }

        [MenuItem("Tools/CROW/Generate Enemy_Knife 12 Parts (Fresh C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string absPartsDir = Path.Combine(projectRoot, PartsRelDir);
            string absBasePath = Path.Combine(projectRoot, BaseSpriteRelPath);

            // 1) Fully clear Assets/Sprites/Enemies/Knife/Parts/ before generating 12 crisp PNGs
            ResetPartsDirectory(absPartsDir);

            Texture2D origBaseTex = LoadPngBytes(absBasePath);

            var entries = new List<PartEntry>
            {
                BuildAndSaveHead(origBaseTex, absPartsDir),
                BuildAndSaveTorso(absPartsDir),
                BuildAndSavePelvis(absPartsDir),
                BuildAndSaveArmRUpper(absPartsDir),
                BuildAndSaveArmRLower(absPartsDir),
                BuildAndSaveArmLUpper(absPartsDir),
                BuildAndSaveArmLLower(absPartsDir),
                BuildAndSaveKnife(absPartsDir),
                BuildAndSaveLegFrontThigh(absPartsDir),
                BuildAndSaveLegFrontCalf(absPartsDir),
                BuildAndSaveLegBackThigh(absPartsDir),
                BuildAndSaveLegBackCalf(absPartsDir)
            };

            // 2) Refresh & apply identical Unity Sprite TextureImporter settings on all 12 files
            AssetDatabase.Refresh();
            foreach (var e in entries)
                ConfigurePartImporter($"{PartsRelDir}/{e.FileName}");
            AssetDatabase.SaveAssets();

            // 3) Zero-shortcut verification: reload ALL 12 PNG files from disk using File.ReadAllBytes
            var diskTextures = new Texture2D[entries.Count];
            var logReport = new List<string>();
            for (int i = 0; i < entries.Count; i++)
            {
                string absPng = Path.Combine(absPartsDir, entries[i].FileName);
                bool exists = File.Exists(absPng);
                Texture2D loaded = LoadPngBytes(absPng);
                diskTextures[i] = loaded;

                string line = $"[{i + 1:00}] {absPng} | Exists={exists} | Size={loaded.width}x{loaded.height}";
                Debug.Log(line);
                logReport.Add($"{entries[i].FileName}:{loaded.width}x{loaded.height}");
            }

            string absPreviewPath = Path.Combine(projectRoot, PreviewRelPath);
            BuildDiskReloadedPreview12(entries, diskTextures, origBaseTex, absPreviewPath);

            for (int i = 0; i < diskTextures.Length; i++)
                UnityEngine.Object.DestroyImmediate(diskTextures[i]);
            UnityEngine.Object.DestroyImmediate(origBaseTex);

            AssetDatabase.Refresh();
            ConfigurePreviewImporter(PreviewRelPath);
            AssetDatabase.SaveAssets();

            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated 12 parts + preview_knife_parts_12 | {string.Join(" | ", logReport)} | SceneDirty={dirty}";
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
        // 12 Independent Part Builders (32x32 centered, closed #141215/#121014 outlines)
        // =====================================================================
        private static PartEntry BuildAndSaveHead(Texture2D baseTex, string absDir)
        {
            Color32[] buf = new Color32[BaseSize * BaseSize];
            for (int y = 43; y <= 54; y++)
            {
                for (int x = 25; x <= 37; x++)
                {
                    if (y <= 45 && x <= 29) continue; // collar pixels live in 02_Torso
                    Color32 col = baseTex.GetPixel(x, y);
                    if (col.a > 10)
                    {
                        col.a = 255;
                        Set64(buf, x, y, col);
                    }
                }
            }
            // Close rear nape & neck base cleanly with #141215 outline
            Set64(buf, 28, 45, ColSeamOutline);
            Set64(buf, 29, 45, ColSeamOutline);
            Set64(buf, 30, 42, ColSeamOutline);
            Set64(buf, 31, 42, ColSeamOutline);
            Set64(buf, 32, 42, ColSeamOutline);
            Set64(buf, 33, 42, ColSeamOutline);

            return ExportCenteredPart(buf, "01_Head.png", "01_HEAD", absDir);
        }

        private static PartEntry BuildAndSaveTorso(string absDir)
        {
            // Cropped crimson blouson (#5E0F17/#851A24/#33050A) + dark charcoal inner tee (#1E2026) ONLY (separated from Pelvis)
            // Restores complete right rib & chest jacket pixels occluded by front arm in base art.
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

            Color32[] buf = CommitMaskTo64(mask, cols, ColSeamOutline, minY: 27, maxY: 46);
            return ExportCenteredPart(buf, "02_Torso.png", "02_TORSO", absDir);
        }

        private static PartEntry BuildAndSavePelvis(string absDir)
        {
            // Independent Pelvis part: belt + 2px #B8C4D0 buckle + upper cargo pants hip/groin (#191C24/#101217)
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

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline, minY: 22, maxY: 28);
            return ExportCenteredPart(buf, "03_Pelvis.png", "03_PELVIS", absDir);
        }

        private static PartEntry BuildAndSaveArmRUpper(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 fSh = new Vector2(35.2f, 40.5f);
            Vector2 fEl = new Vector2(36.8f, 33.2f);
            PaintCapsule(mask, cols, fSh, fEl, 1.32f, 1.12f, ColJacketBase, ColJacketHi, ColJacketDark, new Vector2(0.90f, 0.35f), minY: 33);

            Color32[] buf = CommitMaskTo64(mask, cols, ColSeamOutline, minY: 31, maxY: 43);
            return ExportCenteredPart(buf, "04_Arm_R_Upper.png", "04_ARM_R_UP", absDir);
        }

        private static PartEntry BuildAndSaveArmRLower(string absDir)
        {
            // Forearm with 1~2px elbow socket allowance (starts at Y=34.5 above elbow 33.2) + 2px #FF2A2A + knife fist (NO knife)
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 fElSocket = new Vector2(36.6f, 34.4f); // +1.2px joint socket margin
            Vector2 fWr = new Vector2(36.5f, 26.8f);
            PaintCapsule(mask, cols, fElSocket, fWr, 1.14f, 0.96f, ColJacketBase, ColJacketHi, ColJacketDark, new Vector2(0.90f, 0.35f), minY: 27);

            mask[36, 26] = true; cols[36, 26] = ColWristTape;
            mask[37, 26] = true; cols[37, 26] = ColWristTape;
            mask[36, 25] = true; cols[36, 25] = ColSkinBase;
            mask[37, 25] = true; cols[37, 25] = ColSkinHi;
            mask[36, 24] = true; cols[36, 24] = ColSkinShadow;
            mask[37, 24] = true; cols[37, 24] = ColSkinBase;

            Color32[] buf = CommitMaskTo64(mask, cols, ColSeamOutline, minY: 22, maxY: 37);
            return ExportCenteredPart(buf, "05_Arm_R_Lower.png", "05_ARM_R_LO", absDir);
        }

        private static PartEntry BuildAndSaveArmLUpper(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 rSh = new Vector2(26.2f, 40.2f);
            Vector2 rEl = new Vector2(23.2f, 33.0f);
            PaintCapsule(mask, cols, rSh, rEl, 1.36f, 1.15f, ColJacketDark, ColJacketBase, ColJacketDark, new Vector2(-0.85f, 0.45f), minY: 33);

            Color32[] buf = CommitMaskTo64(mask, cols, ColSeamOutline, minY: 31, maxY: 43);
            return ExportCenteredPart(buf, "06_Arm_L_Upper.png", "06_ARM_L_UP", absDir);
        }

        private static PartEntry BuildAndSaveArmLLower(string absDir)
        {
            // Restored pocket-free back forearm + 1~2px elbow socket allowance + 2px #FF2A2A + completed empty fist
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 rElSocket = new Vector2(23.6f, 34.2f); // +1.2px joint socket margin
            Vector2 rWr = new Vector2(26.6f, 26.8f);
            PaintCapsule(mask, cols, rElSocket, rWr, 1.15f, 0.98f, ColJacketBase, ColJacketBase, ColJacketDark, new Vector2(-0.85f, 0.45f), minY: 27);

            mask[26, 26] = true; cols[26, 26] = ColWristTape;
            mask[27, 26] = true; cols[27, 26] = ColWristTape;
            mask[26, 25] = true; cols[26, 25] = ColSkinBase;
            mask[27, 25] = true; cols[27, 25] = ColSkinHi;
            mask[26, 24] = true; cols[26, 24] = ColSkinShadow;
            mask[27, 24] = true; cols[27, 24] = ColSkinBase;

            Color32[] buf = CommitMaskTo64(mask, cols, ColSeamOutline, minY: 22, maxY: 37);
            return ExportCenteredPart(buf, "07_Arm_L_Lower.png", "07_ARM_L_LO", absDir);
        }

        private static PartEntry BuildAndSaveKnife(string absDir)
        {
            Color32[] buf = new Color32[BaseSize * BaseSize];

            Set64(buf, 35, 25, ColGrip);
            Set64(buf, 36, 24, ColGrip);
            Set64(buf, 37, 23, ColGuard);
            Set64(buf, 38, 23, ColGuard);

            Set64(buf, 38, 22, ColBladeMune);   Set64(buf, 39, 22, ColBladeWhite);
            Set64(buf, 38, 21, ColBladeMune);   Set64(buf, 39, 21, ColBladeWhite);
            Set64(buf, 39, 20, ColBladeMune);   Set64(buf, 40, 20, ColBladeWhite);
            Set64(buf, 39, 19, ColBladeMune);   Set64(buf, 40, 19, ColBladeWhite);
            Set64(buf, 40, 18, ColBladeMune);   Set64(buf, 41, 18, ColBladeWhite);
            Set64(buf, 40, 17, ColBladeSilver); Set64(buf, 41, 17, ColBladeWhite);
            Set64(buf, 41, 16, ColBladeSilver); Set64(buf, 42, 16, ColBladeWhite);
            Set64(buf, 42, 15, ColBladeSilver);
            Set64(buf, 42, 14, ColBladeWhite);
            Set64(buf, 43, 13, ColBladeWhite);

            return ExportCenteredPart(buf, "08_Knife.png", "08_KNIFE", absDir);
        }

        private static PartEntry BuildAndSaveLegFrontThigh(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 hip = new Vector2(32.8f, 27.0f);
            Vector2 knee = new Vector2(35.3f, 15.5f);
            PaintLegSegment(mask, cols, hip, knee, 2.06f, 1.92f, ColPantsBase, ColPantsHi, new Vector2(0.95f, 0.15f), 15, 26);

            if (mask[35, 19]) cols[35, 19] = ColPantsDark;
            if (mask[36, 19]) cols[36, 19] = ColPantsHi;
            if (mask[35, 20]) cols[35, 20] = ColPantsHi;
            if (mask[36, 20]) cols[36, 20] = ColPantsHi;
            if (mask[35, 18]) cols[35, 18] = ColPantsDark;
            if (mask[35, 16]) cols[35, 16] = ColPantsHi;

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline, minY: 14, maxY: 27);
            return ExportCenteredPart(buf, "09_Leg_Front_Thigh.png", "09_LEG_F_THIGH", absDir);
        }

        private static PartEntry BuildAndSaveLegFrontCalf(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 knee = new Vector2(35.3f, 15.5f);
            Vector2 ankle = new Vector2(37.8f, 4.0f);
            PaintLegSegment(mask, cols, knee, ankle, 1.92f, 1.78f, ColPantsBase, ColPantsHi, new Vector2(0.95f, 0.15f), 4, 15);
            if (mask[36, 15]) cols[36, 15] = ColPantsDark;
            if (mask[37, 14]) cols[37, 14] = ColPantsHi;

            StampCombatBoot(mask, cols, xMin: 36, xMax: 41, withHighlight: true);

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline, minY: 0, maxY: 16);
            return ExportCenteredPart(buf, "10_Leg_Front_Calf.png", "10_LEG_F_CALF", absDir);
        }

        private static PartEntry BuildAndSaveLegBackThigh(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 hip = new Vector2(28.2f, 27.0f);
            Vector2 knee = new Vector2(26.35f, 15.5f);
            PaintLegSegment(mask, cols, hip, knee, 2.02f, 1.87f, ColPantsDark, ColPantsBase, new Vector2(0.85f, 0.10f), 15, 26);

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline, minY: 14, maxY: 27);
            return ExportCenteredPart(buf, "11_Leg_Back_Thigh.png", "11_LEG_B_THIGH", absDir);
        }

        private static PartEntry BuildAndSaveLegBackCalf(string absDir)
        {
            var mask = new bool[BaseSize, BaseSize];
            var cols = new Color32[BaseSize, BaseSize];

            Vector2 knee = new Vector2(26.35f, 15.5f);
            Vector2 ankle = new Vector2(24.5f, 4.0f);
            PaintLegSegment(mask, cols, knee, ankle, 1.87f, 1.72f, ColPantsDark, ColPantsBase, new Vector2(0.85f, 0.10f), 4, 15);

            StampCombatBoot(mask, cols, xMin: 21, xMax: 26, withHighlight: false);

            Color32[] buf = CommitMaskTo64(mask, cols, ColOutline, minY: 0, maxY: 16);
            return ExportCenteredPart(buf, "12_Leg_Back_Calf.png", "12_LEG_B_CALF", absDir);
        }

        private static void StampCombatBoot(bool[,] mask, Color32[,] cols, int xMin, int xMax, bool withHighlight)
        {
            for (int y = 0; y <= 3; y++)
            {
                int left = xMin;
                int right = y <= 1 ? xMax : (y == 2 ? xMax - 1 : xMin + 2);
                for (int x = left; x <= right; x++)
                {
                    mask[x, y] = true;
                    cols[x, y] = (withHighlight && y == 2 && x >= left + 1 && x <= right - 1) ? ColBootHi : ColBootBase;
                }
            }
        }

        private static void PaintCapsule(bool[,] mask, Color32[,] cols, Vector2 a, Vector2 b,
            float rA, float rB, Color32 baseCol, Color32 hiCol, Color32 darkCol, Vector2 hiDir, int minY)
        {
            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            Vector2 hDir = hiDir.normalized;

            int y0 = Mathf.Max(minY, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - rA - 1));
            int y1 = Mathf.Min(BaseSize - 2, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + rA + 1));
            int x0 = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - rA - 2));
            int x1 = Mathf.Min(BaseSize - 2, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + rA + 2));

            for (int y = y0; y <= y1; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
                    Vector2 cPt = a + ab * t;
                    float r = Mathf.Lerp(rA, rB, t);
                    Vector2 off = p - cPt;
                    if (off.magnitude > r) continue;

                    mask[x, y] = true;
                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, hDir) : 0f;
                    if (side > 0.22f && off.magnitude > r * 0.15f) cols[x, y] = hiCol;
                    else if (side < -0.25f && off.magnitude > r * 0.18f) cols[x, y] = darkCol;
                    else cols[x, y] = baseCol;
                }
            }
        }

        private static void PaintLegSegment(bool[,] mask, Color32[,] cols, Vector2 top, Vector2 bot,
            float rTop, float rBot, Color32 baseCol, Color32 hiCol, Vector2 hiDir, int minY, int maxY)
        {
            Vector2 ab = bot - top;
            float lenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            Vector2 hDir = hiDir.normalized;

            int x0 = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(top.x, bot.x) - rTop - 2));
            int x1 = Mathf.Min(BaseSize - 2, Mathf.CeilToInt(Mathf.Max(top.x, bot.x) + rTop + 2));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = x0; x <= x1; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float t = Mathf.Clamp01(Vector2.Dot(p - top, ab) / lenSq);
                    Vector2 cPt = top + ab * t;
                    float r = Mathf.Lerp(rTop, rBot, t);
                    Vector2 off = p - cPt;
                    if (off.magnitude > r) continue;

                    mask[x, y] = true;
                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, hDir) : 0f;
                    cols[x, y] = (side > 0.35f && off.magnitude > r * 0.25f) ? hiCol : baseCol;
                }
            }
        }

        private static Color32[] CommitMaskTo64(bool[,] mask, Color32[,] cols, Color32 outlineCol, int minY, int maxY)
        {
            Color32[] buf = new Color32[BaseSize * BaseSize];
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = 0; x < BaseSize; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < BaseSize && ny >= minY && ny <= maxY && mask[nx, ny])
                        {
                            Set64(buf, x, y, outlineCol);
                            break;
                        }
                    }
                }
            }

            for (int y = minY; y <= maxY; y++)
                for (int x = 0; x < BaseSize; x++)
                    if (mask[x, y]) Set64(buf, x, y, cols[x, y]);

            return buf;
        }

        private static PartEntry ExportCenteredPart(Color32[] buf64, string fileName, string label, string absDir)
        {
            int minX = BaseSize, minY = BaseSize, maxX = -1, maxY = -1;
            for (int y = 0; y < BaseSize; y++)
                for (int x = 0; x < BaseSize; x++)
                    if (buf64[y * BaseSize + x].a > 0)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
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

            var tex = new Texture2D(PartSize, PartSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.SetPixels32(partPx);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(absDir, fileName), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            return new PartEntry
            {
                FileName = fileName,
                Label = label,
                OriginXIn64 = -offX,
                OriginYIn64 = -offY
            };
        }

        private static void Set64(Color32[] buf, int x, int y, Color32 c)
        {
            if (x < 0 || x >= BaseSize || y < 0 || y >= BaseSize || c.a == 0) return;
            buf[y * BaseSize + x] = c;
        }

        // =====================================================================
        // Disk-Reloaded Verification Sheet (1024x512, Left 4x3 Grid, Right Comparison)
        // Builds preview strictly from the 12 disk-loaded PNG files via File.ReadAllBytes
        // =====================================================================
        private static void BuildDiskReloadedPreview12(List<PartEntry> entries, Texture2D[] diskTextures,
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
            int cellW = leftPaneW / cols;     // 171px
            int cellH = PreviewHeight / rows; // 170px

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

            // Left 4x3 Grid: All 12 disk-loaded 32x32 PNG files scaled 4x Nearest-Neighbor
            for (int i = 0; i < entries.Count; i++)
            {
                int r = i / cols;
                int cIdx = i % cols;
                int cellLeft = cIdx * cellW;
                int cellTop = PreviewHeight - r * cellH;
                int cellBot = cellTop - cellH;

                DrawPixelText(previewTex, cellLeft + 8, cellTop - 10, entries[i].Label, 2, labelCol);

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

            // Right Area: ASSEMBLED FROM 12 FILES (pure coordinate placement of disk-loaded textures) vs ORIGINAL
            var assembledTex = AssembleStrictlyFromDisk12(entries, diskTextures);

            DrawPixelText(previewTex, leftPaneW + 10, PreviewHeight - 12, "ASSEMBLED FROM 12 FILES", 2, checkCol);
            DrawPixelText(previewTex, leftPaneW + 244, PreviewHeight - 12, "ORIGINAL", 2, labelCol);

            StampFull64Texture4x(previewTex, assembledTex, leftPaneW - 14, assemblyBaseY);
            StampFull64Texture4x(previewTex, origBaseTex, leftPaneW + 148, assemblyBaseY);

            UnityEngine.Object.DestroyImmediate(assembledTex);

            previewTex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, previewTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(previewTex);
        }

        private static Texture2D AssembleStrictlyFromDisk12(List<PartEntry> entries, Texture2D[] diskTextures)
        {
            // Pure coordinate stamping order for the 12 disk-loaded 32x32 PNG files:
            // Back Forearm -> Back Thigh -> Back Calf -> Front Thigh -> Front Calf -> Torso -> Pelvis(Belt) -> Back Upper Arm -> Head -> Knife -> Front Upper Arm -> Front Forearm
            int[] layerOrder = { 6, 10, 11, 8, 9, 1, 2, 5, 0, 7, 3, 4 };

            var outTex = new Texture2D(BaseSize, BaseSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            Color32[] canvas = new Color32[BaseSize * BaseSize];

            foreach (int idx in layerOrder)
            {
                Texture2D src = diskTextures[idx];
                int ox = entries[idx].OriginXIn64;
                int oy = entries[idx].OriginYIn64;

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
                            canvas[dy * BaseSize + dx] = p;
                        }
                    }
                }
            }

            outTex.SetPixels32(canvas);
            outTex.Apply();
            return outTex;
        }

        private static bool GetOpaqueBounds(Texture2D tex, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = tex.width; minY = tex.height; maxX = -1; maxY = -1;
            Color32[] px = tex.GetPixels32();
            for (int y = 0; y < tex.height; y++)
                for (int x = 0; x < tex.width; x++)
                    if (px[y * tex.width + x].a > 10)
                    {
                        if (x < minX) minX = x;
                        if (y < minY) minY = y;
                        if (x > maxX) maxX = x;
                        if (y > maxY) maxY = y;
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
