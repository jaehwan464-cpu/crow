using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class CrowLandGenerator
    {
        private const int FrameSize = 64;
        private const int FrameCount = 3;
        private const int SheetWidth = FrameSize * FrameCount;      // 192
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int PreviewWidth = SheetWidth * PreviewScale;   // 768
        private const int PreviewHeight = SheetHeight * PreviewScale; // 256

        // Keep exact project sheet PPU & pivot so CROW_Land matches CROW_Idle / Run / Air / Crouch / WallJump 1:1 in-game
        private const float SheetPPU = 32f;
        private static readonly Vector2 SheetPivot = new Vector2(0.5f, 2f / FrameSize); // (0.5, 0.03125)
        private const int GroundY = 1; // y_tex=1 matches CROW_Idle F0 lowest pixel row (y_pil=62)

        private const string IdleSheetPath = "Assets/Sprites/Crow/Sheets/CROW_Idle.png";
        private const string SheetAssetPath = "Assets/Sprites/Crow/Sheets/CROW_Land.png";
        private const string PreviewAssetPath = "Assets/Sprites/Crow/preview_land_v2.png";
        private const string AnimAssetPath = "Assets/Animations/CROW/CROW_Land.anim";

        // Exact lower-body trouser palette from CROW_Idle.png F0
        private static readonly Color32 ColOutline = new Color32(0, 1, 14, 255);
        private static readonly Color32 ColSuitRight = new Color32(15, 17, 30, 255);
        private static readonly Color32 ColSuitLeft = new Color32(13, 15, 28, 255);
        private static readonly Color32 ColCreaseRight = new Color32(33, 37, 48, 255);
        private static readonly Color32 ColCreaseLeft = new Color32(27, 27, 39, 255);

        // Landing micro-spark dots (F1 only)
        private static readonly Color32 ColCyan = new Color32(0, 240, 255, 255);
        private static readonly Color32 ColWhite = new Color32(255, 255, 255, 255);

        private sealed class FrameCanvas
        {
            public readonly Color32[] Pixels = new Color32[FrameSize * FrameSize];

            public void SetPixel(int x, int y, Color32 c)
            {
                if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize) return;
                if (c.a == 0) return;
                Pixels[y * FrameSize + x] = c;
            }

            public Color32 GetPixel(int x, int y)
            {
                if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize) return default;
                return Pixels[y * FrameSize + x];
            }

            public bool HasPixel(int x, int y) => GetPixel(x, y).a > 0;

            public int GetMinY()
            {
                for (int y = 0; y < FrameSize; y++)
                    for (int x = 0; x < FrameSize; x++)
                        if (HasPixel(x, y)) return y;
                return FrameSize;
            }

            public int GetMaxY()
            {
                for (int y = FrameSize - 1; y >= 0; y--)
                    for (int x = 0; x < FrameSize; x++)
                        if (HasPixel(x, y)) return y;
                return -1;
            }

            public string GetFeetSpanAtGround()
            {
                int minX = FrameSize, maxX = -1;
                for (int x = 0; x < FrameSize; x++)
                {
                    if (HasPixel(x, GroundY))
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                    }
                }
                return maxX >= minX ? $"[{minX}..{maxX}]" : "none";
            }
        }

        [MenuItem("Tools/CROW/Generate CROW_Land (C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            Color32[] idleF0 = LoadIdleFrame0(Path.Combine(projectRoot, IdleSheetPath));

            var frames = new FrameCanvas[FrameCount];
            // F1: exact CROW_Idle F0 upper body translated -4px along Y + bent knee absorption + 2+2 micro-spark dots
            frames[0] = BuildLandFrame(idleF0, dropY: 4, rearKneeX: 25.2f, frontKneeX: 36.2f, addLandingSparks: true);
            // F2: exact CROW_Idle F0 upper body translated -2px along Y + mid-rebound knees (no sparks)
            frames[1] = BuildLandFrame(idleF0, dropY: 2, rearKneeX: 24.0f, frontKneeX: 34.8f, addLandingSparks: false);
            // F3: 100% pixel-identical CROW_Idle F0 (0px offset)
            frames[2] = BuildExactIdleFrame(idleF0);

            // Save 192x64 sprite sheet
            var sheetTex = new Texture2D(SheetWidth, SheetHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            sheetTex.SetPixels32(new Color32[SheetWidth * SheetHeight]);

            var metrics = new List<string>();
            for (int f = 0; f < FrameCount; f++)
            {
                metrics.Add($"F{f + 1}:Y=[{frames[f].GetMinY()}..{frames[f].GetMaxY()}],Feet={frames[f].GetFeetSpanAtGround()}");
                for (int y = 0; y < FrameSize; y++)
                {
                    for (int x = 0; x < FrameSize; x++)
                    {
                        Color32 c = frames[f].GetPixel(x, y);
                        if (c.a > 0)
                            sheetTex.SetPixel(f * FrameSize + x, y, c);
                    }
                }
            }
            sheetTex.Apply();

            string absSheetPath = Path.Combine(projectRoot, SheetAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absSheetPath) ?? string.Empty);
            File.WriteAllBytes(absSheetPath, sheetTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheetTex);

            int f3CrownY = frames[2].GetMaxY();
            BuildPreviewSheet(frames, f3CrownY, Path.Combine(projectRoot, PreviewAssetPath));

            AssetDatabase.Refresh();
            var sprites = ConfigureAndSliceSheet(SheetAssetPath);
            ConfigurePreviewTexture(PreviewAssetPath);
            UpdateLandAnimation(AnimAssetPath, sprites);
            AssetDatabase.SaveAssets();

            var importer = AssetImporter.GetAtPath(SheetAssetPath) as TextureImporter;
            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated CROW_Land v2 & preview_land_v2 | {string.Join(" | ", metrics)} | " +
                   $"PPU={(importer != null ? importer.spritePixelsPerUnit : 0)}, Sprites={sprites.Length}, SceneDirty={dirty}";
        }

        private static FrameCanvas BuildExactIdleFrame(Color32[] idleF0)
        {
            var c = new FrameCanvas();
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (idleF0[y * FrameSize + x].a > 0)
                        c.SetPixel(x, y, idleF0[y * FrameSize + x]);
            return c;
        }

        private static FrameCanvas BuildLandFrame(Color32[] idleF0, int dropY, float rearKneeX, float frontKneeX, bool addLandingSparks)
        {
            var c = new FrameCanvas();

            // 1. Draw bent full-proportion legs connecting shifted pelvis (y = 25 - dropY) to exact Idle grounded shoes (y=1..4)
            float hipY = 25f - dropY;
            float kneeY = (hipY + 4f) * 0.5f - (dropY >= 4 ? 1.0f : 0.4f);

            var legMask = new bool[FrameSize, FrameSize];
            var legCols = new Color32[FrameSize, FrameSize];

            // Rear leg (left side): hip (24.5, hipY) -> bent knee -> ankle (21.5, 4)
            FillTrouserSegment(legMask, legCols, new Vector2(24.5f, hipY), new Vector2(rearKneeX, kneeY), 2.35f, ColSuitLeft, ColCreaseLeft, new Vector2(0.8f, 0.2f));
            FillTrouserSegment(legMask, legCols, new Vector2(rearKneeX, kneeY), new Vector2(21.5f, 3.8f), 2.2f, ColSuitLeft, ColCreaseLeft, new Vector2(0.8f, 0.2f));

            // Front leg (right side): hip (32.2, hipY) -> bent knee -> ankle (33.5, 4)
            FillTrouserSegment(legMask, legCols, new Vector2(32.2f, hipY), new Vector2(frontKneeX, kneeY), 2.4f, ColSuitRight, ColCreaseRight, new Vector2(0.9f, 0.2f));
            FillTrouserSegment(legMask, legCols, new Vector2(frontKneeX, kneeY), new Vector2(33.5f, 3.8f), 2.25f, ColSuitRight, ColCreaseRight, new Vector2(0.9f, 0.2f));

            CommitLegMaskWithOutline(c, legMask, legCols);

            // 2. Preserve exact grounded dress shoes from CROW_Idle F0 (y=1..4)
            for (int y = GroundY; y <= 4; y++)
            {
                for (int x = 18; x <= 41; x++)
                {
                    Color32 shoeCol = idleF0[y * FrameSize + x];
                    if (shoeCol.a > 128)
                        c.SetPixel(x, y, shoeCol);
                }
            }

            // 3. Copy 100% unmodified Upper Body + Head + Both Arms + Katana/Scabbard from CROW_Idle F0 shifted straight down by -dropY
            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (!IsUpperBodyOrWeaponPixel(x, y)) continue;
                    Color32 src = idleF0[y * FrameSize + x];
                    if (src.a > 10)
                    {
                        src.a = 255;
                        c.SetPixel(x, y - dropY, src);
                    }
                }
            }

            // 4. Optional restrained 1px landing micro-spark dots beside rear heel & front toe (Y=1..2, 2 dots each)
            if (addLandingSparks)
            {
                // Rear shoe heel edge (left of x=19): 2 crisp 1px dots
                c.SetPixel(17, GroundY, ColCyan);
                c.SetPixel(16, GroundY + 1, ColWhite);

                // Front shoe toe edge (right of x=40): 2 crisp 1px dots
                c.SetPixel(41, GroundY, ColWhite);
                c.SetPixel(42, GroundY + 1, ColCyan);
            }

            return c;
        }

        private static bool IsUpperBodyOrWeaponPixel(int x, int y)
        {
            // Verified directly from CROW_Idle.png F0 pixel layout:
            // y >= 25: torso, belt, jacket hem, both hands, hilt, shoulders, head
            // y 22..25 & x <= 23: right gloved hand & cuff hanging cleanly at side
            // y 20..24 & x <= 20: rear scabbard tail & cyan Kojiri (y=21, x=11)
            if (y >= 25) return true;
            if (y >= 22 && x <= 23) return true;
            if (y >= 20 && x <= 20) return true;
            return false;
        }

        private static void FillTrouserSegment(bool[,] mask, Color32[,] colors, Vector2 a, Vector2 b, float radius,
            Color32 baseCol, Color32 creaseCol, Vector2 highlightDir)
        {
            Vector2 ab = b - a;
            float abLenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            Vector2 hDir = highlightDir.normalized;

            int minX = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 2));
            int maxX = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 2));
            int minY = Mathf.Max(3, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 2));
            int maxY = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + radius + 2));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 ap = new Vector2(x, y) - a;
                    float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / abLenSq);
                    Vector2 closest = a + ab * t;
                    Vector2 offset = new Vector2(x, y) - closest;
                    if (offset.magnitude <= radius)
                    {
                        mask[x, y] = true;
                        float side = Vector2.Dot(offset.normalized, hDir);
                        colors[x, y] = (side > 0.35f && offset.magnitude > radius * 0.30f) ? creaseCol : baseCol;
                    }
                }
            }
        }

        private static void CommitLegMaskWithOutline(FrameCanvas c, bool[,] mask, Color32[,] colors)
        {
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = GroundY + 1; y < FrameSize; y++)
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
                            c.SetPixel(x, y, ColOutline);
                            break;
                        }
                    }
                }
            }

            for (int y = GroundY + 1; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (mask[x, y]) c.SetPixel(x, y, colors[x, y]);
        }

        private static Color32[] LoadIdleFrame0(string absPath)
        {
            byte[] bytes = File.ReadAllBytes(absPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes, false);

            var all = tex.GetPixels32();
            var f0 = new Color32[FrameSize * FrameSize];
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    f0[y * FrameSize + x] = all[y * tex.width + x];

            UnityEngine.Object.DestroyImmediate(tex);
            return f0;
        }

        // =====================================================================
        // 768x256 4x Nearest-Neighbor Inspection Sheet (F3 Crown Dashed Line, Bottom Ground Line)
        // =====================================================================
        private static void BuildPreviewSheet(FrameCanvas[] frames, int f3CrownY, string absPreviewPath)
        {
            var tex = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(30, 34, 44, 255);
            Color32 bgB = new Color32(38, 43, 55, 255);
            Color32 floorSub = new Color32(20, 24, 32, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crownDashed = new Color32(255, 196, 64, 255);
            Color32 stepDashed = new Color32(115, 175, 220, 180);
            Color32 divCol = new Color32(95, 110, 140, 255);
            Color32 tickCol = new Color32(235, 245, 255, 255);

            int groundYPreview = GroundY * PreviewScale;
            int f3CrownPreview = f3CrownY * PreviewScale + (PreviewScale - 1);
            int f2CrownPreview = (f3CrownY - 2) * PreviewScale + (PreviewScale - 1);
            int f1CrownPreview = (f3CrownY - 4) * PreviewScale + (PreviewScale - 1);

            for (int y = 0; y < PreviewHeight; y++)
            {
                for (int x = 0; x < PreviewWidth; x++)
                {
                    Color32 col;
                    if (y < groundYPreview)
                        col = floorSub;
                    else
                        col = (((x / 16) + (y / 16)) % 2 == 0) ? bgA : bgB;

                    // Bottom 0px ground baseline
                    if (y == groundYPreview || y == groundYPreview - 1)
                        col = groundLine;

                    // Top dashed reference line at F3 (CROW_Idle) exact crown height
                    if (y == f3CrownPreview && (x / 8) % 2 == 0)
                        col = crownDashed;

                    // Subtle -2px and -4px step reference ticks only at cell edges (left 16px, never crossing body)
                    int localX = x % (FrameSize * PreviewScale);
                    if ((y == f2CrownPreview || y == f1CrownPreview) && localX < 18 && (x / 4) % 2 == 0)
                        col = stepDashed;

                    // Small center tick ONLY below the ground baseline (ZERO vertical lines across character)
                    if (y < groundYPreview && (localX == 30 * PreviewScale || localX == 30 * PreviewScale + 1))
                        col = tickCol;

                    // Cell dividers
                    if (x > 0 && x % (FrameSize * PreviewScale) == 0)
                        col = divCol;

                    tex.SetPixel(x, y, col);
                }
            }

            // 4x Nearest-Neighbor sprite copy
            for (int f = 0; f < FrameCount; f++)
            {
                int frameOffsetX = f * FrameSize * PreviewScale;
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 src = frames[f].GetPixel(sx, sy);
                        if (src.a == 0) continue;
                        int bx = frameOffsetX + sx * PreviewScale;
                        int by = sy * PreviewScale;
                        for (int oy = 0; oy < PreviewScale; oy++)
                            for (int ox = 0; ox < PreviewScale; ox++)
                                tex.SetPixel(bx + ox, by + oy, src);
                    }
                }

                // Crisp top-left tag showing F1 (-4), F2 (-2), F3 (0)
                DrawFrameTag(tex, frameOffsetX + 8, PreviewHeight - 6, f + 1);
            }

            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void DrawFrameTag(Texture2D tex, int startX, int startY, int frameNum)
        {
            Color32 col = new Color32(100, 240, 255, 255);
            string[] glyphF = { "111", "100", "110", "100", "100" };
            string[][] digits =
            {
                new[] { "010", "110", "010", "010", "111" }, // 1
                new[] { "111", "001", "111", "100", "111" }, // 2
                new[] { "111", "001", "111", "001", "111" }  // 3
            };
            DrawGlyph(tex, startX, startY, glyphF, 2, col);
            DrawGlyph(tex, startX + 9, startY, digits[Mathf.Clamp(frameNum - 1, 0, 2)], 2, col);
        }

        private static void DrawGlyph(Texture2D tex, int x0, int yTop, string[] rows, int scale, Color32 col)
        {
            for (int r = 0; r < rows.Length; r++)
            {
                for (int c = 0; c < rows[r].Length; c++)
                {
                    if (rows[r][c] != '1') continue;
                    for (int sy = 0; sy < scale; sy++)
                        for (int sx = 0; sx < scale; sx++)
                            tex.SetPixel(x0 + c * scale + sx, yTop - r * scale - sy, col);
                }
            }
        }

        // =====================================================================
        // Unity TextureImporter & 16 FPS Animation Clip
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
                string spriteName = $"CROW_Land_{i}";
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

        private static void UpdateLandAnimation(string animPath, Sprite[] sprites)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(animPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                Directory.CreateDirectory(Path.GetDirectoryName(animPath) ?? string.Empty);
                AssetDatabase.CreateAsset(clip, animPath);
            }

            clip.frameRate = 16f;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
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
                    time = i / 16f,
                    value = sprites[i]
                };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);
            EditorUtility.SetDirty(clip);
        }
    }
}
