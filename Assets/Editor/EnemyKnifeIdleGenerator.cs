using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeIdleGenerator
    {
        private const int FrameSize = 64;
        private const int FrameCount = 4;
        private const int SheetWidth = FrameSize * FrameCount;      // 256
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int PreviewWidth = SheetWidth * PreviewScale;   // 1024
        private const int PreviewHeight = SheetHeight * PreviewScale; // 256
        private const float SheetPPU = 64f;
        private static readonly Vector2 SheetPivot = new Vector2(0.5f, 0f);
        private const int GroundY = 1; // Matches enemy_knife_clean_64.png grounded boot contact row

        private const string SourceBasePath = "Assets/Sprites/Enemies/Knife/enemy_knife_clean_64.png";
        private const string SheetAssetPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Idle.png";
        private const string PreviewAssetPath = "Assets/Sprites/Enemies/Knife/preview_knife_idle_v8.png";
        private const string AnimAssetPath = "Assets/Animations/Enemies/Knife/Enemy_Knife_Idle.anim";

        // Dark Noir Palette unified with CROW_Idle & enemy_knife_clean_64.png
        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);
        private static readonly Color32 ColSeamOutline = new Color32(18, 16, 20, 255);
        private static readonly Color32 ColPantsDark = new Color32(16, 18, 24, 255);
        private static readonly Color32 ColPantsBase = new Color32(24, 27, 34, 255);
        private static readonly Color32 ColPantsHi = new Color32(38, 43, 54, 255);
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);
        private static readonly Color32 ColJacketDark = new Color32(54, 6, 11, 255);
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);
        private static readonly Color32 ColHairBase = new Color32(26, 22, 25, 255);
        private static readonly Color32 ColHairHi = new Color32(59, 51, 61, 255);
        private static readonly Color32 ColBladeMune = new Color32(92, 104, 120, 255);
        private static readonly Color32 ColBladeSilver = new Color32(200, 212, 224, 255); // #C8D4E0
        private static readonly Color32 ColBladeWhite = new Color32(255, 255, 255, 255);

        private sealed class FrameCanvas
        {
            public readonly Color32[] Pixels = new Color32[FrameSize * FrameSize];

            public void Set(int x, int y, Color32 c)
            {
                if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize || c.a == 0) return;
                Pixels[y * FrameSize + x] = c;
            }

            public Color32 Get(int x, int y)
            {
                if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize) return default;
                return Pixels[y * FrameSize + x];
            }

            public bool Has(int x, int y) => Get(x, y).a > 0;

            public int MinY()
            {
                for (int y = 0; y < FrameSize; y++)
                    for (int x = 0; x < FrameSize; x++)
                        if (Has(x, y)) return y;
                return FrameSize;
            }

            public int MaxY()
            {
                for (int y = FrameSize - 1; y >= 0; y--)
                    for (int x = 0; x < FrameSize; x++)
                        if (Has(x, y)) return y;
                return -1;
            }

            public string GetFeetSpanAtGround()
            {
                int minX = FrameSize, maxX = -1;
                for (int x = 0; x < FrameSize; x++)
                {
                    if (Has(x, GroundY))
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                    }
                }
                return maxX >= minX ? $"[{minX}..{maxX}]" : "none";
            }
        }

        [MenuItem("Tools/CROW/Generate Enemy_Knife_Idle (C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Color32[] srcPixels = LoadSourcePixels(Path.Combine(projectRoot, SourceBasePath));

            var frames = new FrameCanvas[FrameCount];
            // F1: 100% pixel-identical to enemy_knife_clean_64.png
            frames[0] = BuildFrame1_ExactBase(srcPixels);
            // F2: Inhale & Guard Tension (Body/Head Y-1, knee flex, Lead hand +1X, Knife hand -1X)
            frames[1] = BuildFrame2_InhaleTension(srcPixels);
            // F3: Hold Breath & Blade Glint (Body/Head Y-1, back hair flutter 1-2px, blade glint +2px toward tip)
            frames[2] = BuildFrame3_HoldAndGlint(srcPixels, frames[1]);
            // F4: Exhale Bridge (knees straightening smoothly back toward F1, head Y=51, lead arm settling +1X->0)
            frames[3] = BuildFrame4_ExhaleBridge(srcPixels);

            // Save 256x64 sprite sheet
            var sheetTex = new Texture2D(SheetWidth, SheetHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            sheetTex.SetPixels32(new Color32[SheetWidth * SheetHeight]);

            var metrics = new List<string>();
            for (int f = 0; f < FrameCount; f++)
            {
                metrics.Add($"F{f + 1}:Y=[{frames[f].MinY()}..{frames[f].MaxY()}],Feet={frames[f].GetFeetSpanAtGround()}");
                for (int y = 0; y < FrameSize; y++)
                    for (int x = 0; x < FrameSize; x++)
                    {
                        Color32 c = frames[f].Get(x, y);
                        if (c.a > 0) sheetTex.SetPixel(f * FrameSize + x, y, c);
                    }
            }
            sheetTex.Apply();

            string absSheetPath = Path.Combine(projectRoot, SheetAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absSheetPath) ?? string.Empty);
            File.WriteAllBytes(absSheetPath, sheetTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheetTex);

            int f1CrownY = frames[0].MaxY();
            BuildPreviewSheet(frames, f1CrownY, Path.Combine(projectRoot, PreviewAssetPath));

            AssetDatabase.Refresh();
            var sprites = ConfigureAndSliceSheet(SheetAssetPath);
            ConfigurePreviewTexture(PreviewAssetPath);
            UpdateIdleAnimation(AnimAssetPath, sprites);
            AssetDatabase.SaveAssets();

            var importer = AssetImporter.GetAtPath(SheetAssetPath) as TextureImporter;
            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated Enemy_Knife_Idle & preview_knife_idle_v8 | {string.Join(" | ", metrics)} | " +
                   $"PPU={(importer != null ? importer.spritePixelsPerUnit : 0)}, Sprites={sprites.Length}, SceneDirty={dirty}";
        }

        // =====================================================================
        // F1: 100% Pixel-Identical Base Pose
        // =====================================================================
        private static FrameCanvas BuildFrame1_ExactBase(Color32[] src)
        {
            var c = new FrameCanvas();
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                {
                    Color32 p = src[y * FrameSize + x];
                    if (p.a > 10) { p.a = 255; c.Set(x, y, p); }
                }
            return c;
        }

        // =====================================================================
        // F2: Inhale (Straight Legs & Boots LOCKED at GroundY; Upper Body + Arms + Knife shifted Y-1)
        // =====================================================================
        private static FrameCanvas BuildFrame2_InhaleTension(Color32[] src)
        {
            var c = new FrameCanvas();

            // 1. Paint LOCKED straight A-stance legs & grounded boots (y=1..20) cleanly via shared base generator
            EnemyKnifeBaseGenerator.PaintLockedStandingLegsToBuffer(c.Pixels, maxY: 20);

            // 2. Copy Upper Body + Pompadour Head + Pocket Arm + Rear Knife Arm directly shifted (X+0, Y-1)
            for (int y = 21; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    Color32 p = src[y * FrameSize + x];
                    if (p.a > 10) { p.a = 255; c.Set(x, y - 1, p); }
                }
            }

            // 3. Copy Forward-Downward Sashimi Knife Blade pixels (x=28..39, y=13..20) shifted down (X+0, Y-1)
            for (int y = 13; y <= 20; y++)
            {
                for (int x = 28; x <= 39; x++)
                {
                    if (!IsLowerKnifeBladePixel(x, y)) continue;
                    Color32 p = src[y * FrameSize + x];
                    if (p.a > 10) { p.a = 255; c.Set(x, y - 1, p); }
                }
            }

            return c;
        }

        // =====================================================================
        // F3: Hold Breath & Blade Glint (Y-1, F2 silhouette, blade glint +2px toward tip (39, 12))
        // =====================================================================
        private static FrameCanvas BuildFrame3_HoldAndGlint(Color32[] src, FrameCanvas f2)
        {
            var c = new FrameCanvas();
            Array.Copy(f2.Pixels, c.Pixels, f2.Pixels.Length);

            // Shift lowered blade white edge glint +2px toward tip (in F2/F3 blade sits at x=28..39, y=12..20)
            c.Set(28, 19, ColBladeSilver); // Dim guard-base cutting edge pixels
            c.Set(29, 18, ColBladeSilver);
            c.Set(30, 17, ColBladeSilver);
            c.Set(34, 16, ColBladeWhite);  // Shimmer advances toward tapered blade & tip
            c.Set(35, 15, ColBladeWhite);
            c.Set(36, 14, ColBladeWhite);

            return c;
        }

        // =====================================================================
        // F4: Exhale Bridge (Exact standing legs & base upper body at (0,0), 1px jacket lapel highlight)
        // =====================================================================
        private static FrameCanvas BuildFrame4_ExhaleBridge(Color32[] src)
        {
            var c = new FrameCanvas();

            // 1. Copy LOCKED straight A-stance legs & grounded boots (y=1..20) identically to F1
            EnemyKnifeBaseGenerator.PaintLockedStandingLegsToBuffer(c.Pixels, maxY: 20);

            // 2. Copy Upper Body + Pompadour Head + Both Arms directly at (X+0, Y+0)
            for (int y = 21; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    Color32 p = src[y * FrameSize + x];
                    if (p.a > 10) { p.a = 255; c.Set(x, y, p); }
                }
            }

            // 3. Copy Forward-Downward Sashimi Knife Blade pixels (x=28..39, y=13..20) at (X+0, Y+0)
            for (int y = 13; y <= 20; y++)
            {
                for (int x = 28; x <= 39; x++)
                {
                    if (!IsLowerKnifeBladePixel(x, y)) continue;
                    Color32 p = src[y * FrameSize + x];
                    if (p.a > 10) { p.a = 255; c.Set(x, y, p); }
                }
            }

            // 4. Subtle 1px exhale jacket lapel highlight adjustment (#851A24) so F4 bridges smoothly into F1
            c.Set(34, 33, ColJacketHi);

            return c;
        }

        private static bool IsLowerKnifeBladePixel(int x, int y)
        {
            // Exact pixels of the forward-downward 12px Sashimi Blade below y=21 (x=28..39, y=13..20)
            if (x == 28 && y == 20) return true;
            if (x == 29 && (y == 19 || y == 20)) return true;
            if (x == 30 && (y == 18 || y == 19)) return true;
            if (x == 31 && (y == 18 || y == 19)) return true;
            if (x == 32 && (y == 17 || y == 18)) return true;
            if (x == 33 && (y == 16 || y == 17)) return true;
            if (x == 34 && (y == 16 || y == 17)) return true;
            if (x == 35 && y == 16) return true;
            if (x == 36 && y == 15) return true;
            if (x == 37 && y == 15) return true;
            if (x == 38 && y == 14) return true;
            if (x == 39 && y == 13) return true;
            return false;
        }

        private static Color32[] LoadSourcePixels(string absPath)
        {
            byte[] bytes = File.ReadAllBytes(absPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes, false);
            var pixels = tex.GetPixels32();
            UnityEngine.Object.DestroyImmediate(tex);
            return pixels;
        }

        // =====================================================================
        // 1024x256 4x Nearest-Neighbor Inspection Sheet (1 Row, F1..F4, F1 Crown Dashed Line)
        // =====================================================================
        private static void BuildPreviewSheet(FrameCanvas[] frames, int f1CrownY, string absPreviewPath)
        {
            var tex = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(28, 32, 42, 255);
            Color32 bgB = new Color32(36, 41, 53, 255);
            Color32 floorSub = new Color32(18, 22, 30, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crownDashed = new Color32(255, 110, 110, 255);
            Color32 divCol = new Color32(100, 116, 145, 255);
            Color32 tickCol = new Color32(235, 245, 255, 255);

            int groundYPreview = GroundY * PreviewScale;
            int f1CrownPreview = f1CrownY * PreviewScale + (PreviewScale - 1);
            int cellW = FrameSize * PreviewScale; // 256

            for (int y = 0; y < PreviewHeight; y++)
            {
                for (int x = 0; x < PreviewWidth; x++)
                {
                    Color32 col;
                    if (y < groundYPreview)
                        col = floorSub;
                    else
                        col = (((x / 16) + (y / 16)) % 2 == 0) ? bgA : bgB;

                    if (y == groundYPreview || y == groundYPreview - 1)
                        col = groundLine;

                    // Horizontal F1 crown reference dashed line across all 4 frames
                    if (y == f1CrownPreview && (x / 8) % 2 == 0)
                        col = crownDashed;

                    // Small X=32 bottom center tick ONLY below the ground baseline (ZERO vertical lines across character)
                    int localX = x % cellW;
                    if (y < groundYPreview && (localX == 32 * PreviewScale || localX == 32 * PreviewScale + 1))
                        col = tickCol;

                    if (x > 0 && x % cellW == 0)
                        col = divCol;

                    tex.SetPixel(x, y, col);
                }
            }

            // 4x Nearest-Neighbor copy
            for (int f = 0; f < FrameCount; f++)
            {
                int offsetX = f * cellW;
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 src = frames[f].Get(sx, sy);
                        if (src.a == 0) continue;
                        int bx = offsetX + sx * PreviewScale;
                        int by = sy * PreviewScale;
                        for (int oy = 0; oy < PreviewScale; oy++)
                            for (int ox = 0; ox < PreviewScale; ox++)
                                tex.SetPixel(bx + ox, by + oy, src);
                    }
                }

                // Top-left label F1..F4
                DrawFrameTag(tex, offsetX + 8, PreviewHeight - 8, f + 1, new Color32(255, 130, 130, 255));
            }

            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void DrawFrameTag(Texture2D tex, int startX, int startY, int index, Color32 col)
        {
            string[] fGlyph = { "111", "100", "110", "100", "100" };
            string[][] digits =
            {
                new[] { "010", "110", "010", "010", "111" }, // 1
                new[] { "111", "001", "111", "100", "111" }, // 2
                new[] { "111", "001", "111", "001", "111" }, // 3
                new[] { "101", "101", "111", "001", "001" }  // 4
            };
            DrawGlyph(tex, startX, startY, fGlyph, 2, col);
            DrawGlyph(tex, startX + 9, startY, digits[Mathf.Clamp(index - 1, 0, 3)], 2, col);
        }

        private static void DrawGlyph(Texture2D tex, int x0, int yTop, string[] rows, int scale, Color32 col)
        {
            for (int r = 0; r < rows.Length; r++)
                for (int c = 0; c < rows[r].Length; c++)
                    if (rows[r][c] == '1')
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                                tex.SetPixel(x0 + c * scale + sx, yTop - r * scale - sy, col);
        }

        // =====================================================================
        // Unity TextureImporter (Point, PPU=64, Uncompressed, Multiple, Pivot=(0.5,0)) & 10 FPS Loop Clip
        // =====================================================================
        private static Sprite[] ConfigureAndSliceSheet(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException($"Missing TextureImporter for {assetPath}");

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = SheetPPU;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            dataProvider.InitSpriteEditorDataProvider();

            var existing = dataProvider.GetSpriteRects();
            var rects = new SpriteRect[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                string spriteName = $"Enemy_Knife_Idle_{i}";
                GUID id = GUID.Generate();
                if (existing != null)
                {
                    foreach (var er in existing)
                        if (er.name == spriteName) { id = er.spriteID; break; }
                }
                rects[i] = new SpriteRect
                {
                    name = spriteName,
                    rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                    alignment = SpriteAlignment.Custom,
                    pivot = SheetPivot,
                    spriteID = id
                };
            }

            dataProvider.SetSpriteRects(rects);
            dataProvider.Apply();
            importer.SaveAndReimport();

            var assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            var sprites = new List<Sprite>();
            foreach (var obj in assets)
                if (obj is Sprite sp) sprites.Add(sp);
            sprites.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
            return sprites.ToArray();
        }

        private static void ConfigurePreviewTexture(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        private static void UpdateIdleAnimation(string animPath, Sprite[] sprites)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                Directory.CreateDirectory(Path.GetDirectoryName(animPath) ?? string.Empty);
                AssetDatabase.CreateAsset(clip, animPath);
            }

            clip.frameRate = 10f;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = true;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            var binding = new EditorCurveBinding
            {
                type = typeof(SpriteRenderer),
                path = string.Empty,
                propertyName = "m_Sprite"
            };

            var keyframes = new ObjectReferenceKeyframe[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe
                {
                    time = i / 10f,
                    value = sprites[i]
                };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);
            EditorUtility.SetDirty(clip);
        }
    }
}
