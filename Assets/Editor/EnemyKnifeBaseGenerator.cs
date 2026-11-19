using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeBaseGenerator
    {
        private const int FrameSize = 64;
        private const int PreviewScale = 4;
        private const int PreviewWidth = FrameSize * 2 * PreviewScale; // 512
        private const int PreviewHeight = FrameSize * PreviewScale;    // 256
        private const int GroundY = 1;                                 // Aligned to CROW_Idle F0 bottom contact row

        private const string CrowIdlePath = "Assets/Sprites/Crow/Sheets/CROW_Idle.png";
        private const string OutputSpritePath = "Assets/Sprites/Enemies/Knife/enemy_knife_clean_64.png";
        private const string OutputPreviewPath = "Assets/Sprites/Enemies/Knife/preview_knife_base_v8.png";

        // Unified Noir Outlines (#121014)
        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);       // #121014
        private static readonly Color32 ColSeamOutline = new Color32(18, 16, 20, 255);   // #121014

        // Katana ZERO Regent (Pompadour) Hair (#1A1619 base, #3B333D brushed gloss sheen)
        private static readonly Color32 ColHairBase = new Color32(26, 22, 25, 255);      // #1A1619
        private static readonly Color32 ColHairHi = new Color32(59, 51, 61, 255);        // #3B333D

        // Sharp Noir Face & Chiseled Jawline
        private static readonly Color32 ColSkinBase = new Color32(217, 167, 139, 255);   // #D9A78B
        private static readonly Color32 ColSkinShadow = new Color32(168, 121, 96, 255);  // #A87960
        private static readonly Color32 ColSkinDeep = new Color32(140, 88, 66, 255);     // #8C5842
        private static readonly Color32 ColMouth = new Color32(94, 53, 39, 255);         // #5E3527 tight noir scowl
        private static readonly Color32 ColSkinHi = new Color32(237, 196, 172, 255);     // #EDC4AC
        private static readonly Color32 ColEyePupil = new Color32(18, 16, 20, 255);      // #121014
        private static readonly Color32 ColEyeWhite = new Color32(230, 230, 230, 255);   // #E6E6E6

        // Darker Noir Red Inner T-Shirt & Vivid Wrist Taping Accent
        private static readonly Color32 ColRedBright = new Color32(204, 34, 34, 255);    // #CC2222 inner tee
        private static readonly Color32 ColRedShadow = new Color32(150, 20, 20, 255);    // #961414 inner tee shadow
        private static readonly Color32 ColWristTape = new Color32(255, 42, 42, 255);    // #FF2A2A wrist taping

        // Darker Noir Crimson Open Jacket (#5E0F17 / #851A24 / #36060B)
        private static readonly Color32 ColJacketDark = new Color32(54, 6, 11, 255);     // #36060B
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);    // #5E0F17
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);     // #851A24

        // Dark Charcoal Cargo Pants (#181B22 / #262B36 / #101218) & Combat Boots
        private static readonly Color32 ColPantsDark = new Color32(16, 18, 24, 255);     // #101218
        private static readonly Color32 ColPantsBase = new Color32(24, 27, 34, 255);     // #181B22
        private static readonly Color32 ColPantsHi = new Color32(38, 43, 54, 255);       // #262B36
        private static readonly Color32 ColBootBase = new Color32(17, 19, 24, 255);      // #111318
        private static readonly Color32 ColBootHi = new Color32(46, 52, 66, 255);

        // Combat Sashimi Knife (Tsuka #1A1618 -> Guard #3D4652 -> Mune #5C6878 -> Taper #C8D4E0 -> Tip #FFFFFF)
        private static readonly Color32 ColGrip = new Color32(26, 22, 24, 255);          // #1A1618
        private static readonly Color32 ColGuard = new Color32(61, 70, 82, 255);         // #3D4652
        private static readonly Color32 ColBladeMune = new Color32(92, 104, 120, 255);   // #5C6878
        private static readonly Color32 ColBladeSilver = new Color32(200, 212, 224, 255); // #C8D4E0
        private static readonly Color32 ColBladeWhite = new Color32(255, 255, 255, 255);  // #FFFFFF

        private sealed class PixelCanvas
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

            public int MinX()
            {
                for (int x = 0; x < FrameSize; x++)
                    for (int y = 0; y < FrameSize; y++)
                        if (Has(x, y)) return x;
                return FrameSize;
            }

            public int MaxX()
            {
                for (int x = FrameSize - 1; x >= 0; x--)
                    for (int y = 0; y < FrameSize; y++)
                        if (Has(x, y)) return x;
                return -1;
            }
        }

        [MenuItem("Tools/CROW/Generate Enemy_Knife Base (C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate() => GenerateInternal(writePreview: true);

        public static string GenerateBaseSpriteOnly() => GenerateInternal(writePreview: false);

        private static string GenerateInternal(bool writePreview)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            PixelCanvas crowF0 = LoadCrowIdleFrame0(Path.Combine(projectRoot, CrowIdlePath));
            PixelCanvas knife = RenderEnemyKnifeHunchedPose();

            var tex = new Texture2D(FrameSize, FrameSize, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.SetPixels32(knife.Pixels);
            tex.Apply();

            string absSpritePath = Path.Combine(projectRoot, OutputSpritePath);
            Directory.CreateDirectory(Path.GetDirectoryName(absSpritePath) ?? string.Empty);
            File.WriteAllBytes(absSpritePath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);

            if (writePreview)
                BuildComparisonPreview(crowF0, knife, Path.Combine(projectRoot, OutputPreviewPath));

            AssetDatabase.Refresh();
            ConfigureSingleSpriteImporter(OutputSpritePath);
            if (writePreview)
                ConfigurePreviewImporter(OutputPreviewPath);
            AssetDatabase.SaveAssets();

            var importer = AssetImporter.GetAtPath(OutputSpritePath) as TextureImporter;
            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated enemy_knife_clean_64 (preview={writePreview}) | " +
                   $"CROW_F0:Y=[{crowF0.MinY()}..{crowF0.MaxY()}],X=[{crowF0.MinX()}..{crowF0.MaxX()}] | " +
                   $"KNIFE:Y=[{knife.MinY()}..{knife.MaxY()}],X=[{knife.MinX()}..{knife.MaxX()}] | " +
                   $"PPU={(importer != null ? importer.spritePixelsPerUnit : 0)}, SceneDirty={dirty}";
        }

        public static void PaintLockedStandingLegsToBuffer(Color32[] dstPixels, int maxY)
        {
            var c = new PixelCanvas();
            RenderStandingLegs(c, maxY);
            for (int y = GroundY; y <= maxY; y++)
                for (int x = 0; x < FrameSize; x++)
                {
                    Color32 col = c.Get(x, y);
                    if (col.a > 0) dstPixels[y * FrameSize + x] = col;
                }
        }

        private static void RenderStandingLegs(PixelCanvas c, int maxY)
        {
            // -----------------------------------------------------------------
            // LAYER 1: Wide A-Stance Straight Standing Legs (Weight Over Back Leg)
            // Back boot grounded X=25..28; Front boot grounded X=36..40; clear center triangle
            // -----------------------------------------------------------------
            var legMask = new bool[FrameSize, FrameSize];
            var legCols = new Color32[FrameSize, FrameSize];

            // Back leg (left side): planted straight down over X=25..28 carrying body weight
            PaintStraightTrouser(legMask, legCols, new Vector2(27.5f, 21.0f), new Vector2(26.2f, 5.0f), 1.92f, 1.74f,
                ColPantsDark, ColPantsBase, new Vector2(0.8f, 0.1f));
            DrawCombatBoot(legMask, legCols, ankleX: 26, toeExtend: 2); // X=25..28 grounded boot

            // Front leg (right side): wide half-step forward straight leg down to X=36..40
            PaintStraightTrouser(legMask, legCols, new Vector2(33.5f, 21.0f), new Vector2(37.2f, 5.0f), 1.96f, 1.82f,
                ColPantsBase, ColPantsHi, new Vector2(0.95f, 0.1f));
            DrawCombatBoot(legMask, legCols, ankleX: 37, toeExtend: 3); // X=36..40 grounded boot

            CommitLegOutline(c, legMask, legCols, maxY);

            // Inner thigh #101218 depth + subtle front cargo trouser highlight
            if (maxY >= 19)
            {
                c.Set(30, 19, ColPantsDark);
                c.Set(31, 19, ColPantsDark);
            }
            if (maxY >= 20)
            {
                c.Set(30, 20, ColPantsDark);
                c.Set(31, 20, ColPantsDark);
            }
            c.Set(36, 13, ColPantsHi);
            c.Set(37, 12, ColPantsDark);
        }

        private static PixelCanvas RenderEnemyKnifeHunchedPose()
        {
            var c = new PixelCanvas();

            RenderStandingLegs(c, maxY: 21);

            // -----------------------------------------------------------------
            // LAYER 2: Cocky Swagger Torso (Weight on Back Leg, Subtle Back-Lean, Open Crimson Jacket)
            // Front hip exposes dark charcoal trouser pocket zone (X=33..35, Y=22..24) for hand-in-pocket!
            // -----------------------------------------------------------------
            var torsoMask = new bool[FrameSize, FrameSize];
            var torsoCols = new Color32[FrameSize, FrameSize];

            for (int y = 21; y <= 41; y++)
            {
                // Subtle swagger lean-back: waist forward (27..35), proud chest (26..36), strong shoulders (27..35 -> collar 28..34)
                int leftX = y <= 24 ? 27 : (y <= 36 ? 26 : (y <= 39 ? 27 : (y == 40 ? 28 : 29)));
                int rightX = y <= 25 ? 35 : (y <= 37 ? 36 : (y <= 39 ? 35 : (y == 40 ? 34 : 33)));

                for (int x = leftX; x <= rightX; x++)
                {
                    torsoMask[x, y] = true;

                    // Dark waist belt at y=21..22
                    if (y == 21 || (y == 22 && x >= leftX + 1 && x <= rightX - 1))
                    {
                        torsoCols[x, y] = (x == 31 && y == 22) ? ColGuard : ColBootBase;
                        continue;
                    }

                    // Expose front hip pocket area (X=33..35, Y=23..24) under open crimson jacket hem
                    if (y >= 23 && y <= 24 && x >= 33)
                    {
                        torsoCols[x, y] = (x == 33 && y == 23) ? ColOutline : ColPantsBase;
                        continue;
                    }

                    // 3/4 Off-center Dark Red Inner V-Neck T-shirt (#CC2222 / #961414) shifted onto right chest (X=32..34)
                    bool inInnerTee = (y >= 34 && (x == 32 || x == 33 || (y >= 38 && x == 34 && y <= 40))) ||
                                      (y >= 29 && y <= 33 && x == 33);
                    if (inInnerTee)
                    {
                        torsoCols[x, y] = (y >= 34 && x == 33) ? ColRedBright : ColRedShadow;
                    }
                    else if (x == leftX || (y >= 30 && x == 31 && y <= 39) || (y <= 25 && x == 32))
                    {
                        torsoCols[x, y] = ColJacketDark; // Deep rear shadow & inner jacket lapel crease (#36060B)
                    }
                    else if (x == rightX || (y >= 36 && x >= rightX - 1) || (y >= 38 && x >= leftX + 1 && x <= leftX + 3))
                    {
                        torsoCols[x, y] = ColJacketHi;   // Front lapel & shoulder ridge highlight (#851A24)
                    }
                    else
                    {
                        torsoCols[x, y] = ColJacketBase; // Base dark crimson jacket (#5E0F17)
                    }
                }
            }
            // Popped crimson jacket collar wrapping left & right of short neck (eliminates giraffe neck!)
            torsoMask[29, 42] = true; torsoCols[29, 42] = ColJacketDark;
            torsoMask[30, 42] = true; torsoCols[30, 42] = ColJacketBase;
            torsoMask[34, 41] = true; torsoCols[34, 41] = ColJacketHi;
            CommitWithOutline(c, torsoMask, torsoCols);

            // -----------------------------------------------------------------
            // LAYER 3 (FRONT LEFT ARM - HAND IN FRONT POCKET X=34, Y=24):
            // Shoulder (35.5, 37.8) -> Bent Outer Elbow (38.6, 31.5) -> Wrist into Pocket (34.4, 24.5)
            // Leaves crisp triangular breathing gap between chest & bent elbow; 1px #FF2A2A cuff peeks at (34, 24)!
            // -----------------------------------------------------------------
            var farArmMask = new bool[FrameSize, FrameSize];
            var farArmCols = new Color32[FrameSize, FrameSize];

            Vector2 shPos = new Vector2(35.5f, 37.8f);
            Vector2 elPos = new Vector2(38.6f, 31.5f);
            Vector2 wrPos = new Vector2(34.4f, 24.8f);
            Vector2 sideHiDir = new Vector2(0.85f, 0.45f).normalized;

            Vector2 uDir = elPos - shPos;
            float uLenSq = Mathf.Max(0.0001f, Vector2.Dot(uDir, uDir));
            Vector2 fDir = wrPos - elPos;
            float fLenSq = Mathf.Max(0.0001f, Vector2.Dot(fDir, fDir));

            for (int y = 24; y <= 38; y++)
            {
                for (int x = 34; x <= 40; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float tu = Mathf.Clamp01(Vector2.Dot(p - shPos, uDir) / uLenSq);
                    Vector2 cu = shPos + uDir * tu;
                    float du = Vector2.Distance(p, cu);
                    float ru = Mathf.Lerp(1.38f, 1.22f, tu);

                    float tf = Mathf.Clamp01(Vector2.Dot(p - elPos, fDir) / fLenSq);
                    Vector2 cf = elPos + fDir * tf;
                    float df = Vector2.Distance(p, cf);
                    float rf = Mathf.Lerp(1.22f, 1.02f, tf);

                    if (du > ru && df > rf) continue;

                    farArmMask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, sideHiDir) : 0f;
                    if (side > 0.22f && off.magnitude > rUsed * 0.15f)
                        farArmCols[x, y] = ColJacketHi;
                    else if (side < -0.25f && off.magnitude > rUsed * 0.18f)
                        farArmCols[x, y] = ColJacketDark;
                    else
                        farArmCols[x, y] = ColJacketBase;
                }
            }

            // Preserve red inner V-neck & chest center untouched above y=33
            for (int y = 34; y <= 39; y++)
            {
                farArmMask[34, y] = false;
                farArmMask[35, y] = false;
            }
            // Leave crisp 1px negative-space gap at chest-elbow triangle (x=36, y=28..31)
            for (int y = 28; y <= 32; y++)
                farArmMask[36, y] = false;

            int[] sdx = { -1, 1, 0, 0 };
            int[] sdy = { 0, 0, -1, 1 };
            for (int y = 23; y <= 39; y++)
            {
                for (int x = 33; x <= 41; x++)
                {
                    if (farArmMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 34 && nx <= 40 && ny >= 24 && ny <= 38 && farArmMask[nx, ny])
                        {
                            // Smooth shoulder join into jacket without thick ugly vertical seam on upper chest
                            if (!(x <= 36 && y >= 35))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 24; y <= 38; y++)
                for (int x = 34; x <= 40; x++)
                    if (farArmMask[x, y]) c.Set(x, y, farArmCols[x, y]);

            // Pocket Entrance & 1px Exposed Red Wrist Taping (#FF2A2A) tucked into charcoal pants pocket (X=34, Y=24)
            c.Set(34, 24, ColWristTape); // 1px vivid red taping peeking at pocket slit
            c.Set(33, 24, ColSeamOutline);
            c.Set(33, 23, ColSeamOutline);
            c.Set(34, 23, ColSeamOutline); // Pocket mouth line concealing tucked hand inside pants

            // -----------------------------------------------------------------
            // LAYER 4: Katana ZERO Pompadour (Regent) Hair (Crown Y=54px) & Sharp Noir Profile
            // Tall +3px forward-jutting pompadour beak, glossy streaks (#3B333D), clean cheek, 1px compact throat
            // -----------------------------------------------------------------
            string[] headGrid =
            {
                "....OOOOOOOOO...", // y=54 (exact crown Y=54px)
                "...OHLLLLHHHHO..", // y=53 (brushed gloss crown highlight)
                "..OHHLLHHHLLHHO.", // y=52 (+3px bold forward-jutting pompadour beak!)
                ".OHHHHHHHHHHHO..", // y=51 (sleek undercut casting brow shadow)
                ".OHHHHHHHHHHOO..", // y=50 (continuous pompadour hair -> no forehead split)
                ".OHHHHDSSKHHO...", // y=49 (fierce brow tail angled forward-down over eye)
                ".OHHDSSSWPKO....", // y=48 (#E6E6E6 sclera + #121014 fierce glare + straight nose bridge)
                "..OHHSSSSKKSO...", // y=47 (clean cheek + pointed straight noir nose tip)
                "..OHHDSSSSDO....", // y=46 (lean taut noir cheek)
                "...OHDSSSMMO....", // y=45 (thin pressed scowl #5E3527)
                "...OHZDSSDO.....", // y=44 (sharp angular noir jawline)
                "....OZDDDO......", // y=43 (compact tucked chin resting right onto popped collar!)
                ".....OZDO.......", // y=42 (1px masculine throat inside popped crimson lapels)
            };

            const int headStartX = 25;
            const int headTopY = 54;
            for (int row = 0; row < headGrid.Length; row++)
            {
                int gy = headTopY - row;
                string line = headGrid[row];
                for (int col = 0; col < line.Length; col++)
                {
                    char ch = line[col];
                    if (ch == '.') continue;
                    int gx = headStartX + col;
                    Color32 col32 = ch switch
                    {
                        'O' => ColOutline,
                        'H' => ColHairBase,
                        'L' => ColHairHi,
                        'S' => ColSkinBase,
                        'K' => ColSkinHi,
                        'D' => ColSkinShadow,
                        'Z' => ColSkinDeep,
                        'W' => ColEyeWhite,
                        'P' => ColEyePupil,
                        'M' => ColMouth,
                        _ => default
                    };
                    c.Set(gx, gy, col32);
                }
            }

            // -----------------------------------------------------------------
            // LAYER 5 (BACK/RIGHT ARM + RED WRIST TAPE + HIP GRIP (26,23) + FORWARD-DOWN 12PX SASHIMI KNIFE)
            // Relaxed rear arm drops cleanly from back shoulder (27, 38) -> wrist (26, 25) -> hand (26, 23)
            // Twisted grip aims sharp 12px Sashimi Knife forward-down across legs/gap to tip (39, 13)!
            // -----------------------------------------------------------------
            var nearArmMask = new bool[FrameSize, FrameSize];
            var nearArmCols = new Color32[FrameSize, FrameSize];

            Vector2 rSh = new Vector2(27.0f, 37.8f);
            Vector2 rEl = new Vector2(24.9f, 31.4f);
            Vector2 rWr = new Vector2(26.0f, 25.4f);
            Vector2 rearHiDir = new Vector2(-0.95f, 0.25f).normalized;

            Vector2 ruDir = rEl - rSh;
            float ruLenSq = Mathf.Max(0.0001f, Vector2.Dot(ruDir, ruDir));
            Vector2 rfDir = rWr - rEl;
            float rfLenSq = Mathf.Max(0.0001f, Vector2.Dot(rfDir, rfDir));

            for (int y = 25; y <= 38; y++)
            {
                for (int x = 23; x <= 28; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float tu = Mathf.Clamp01(Vector2.Dot(p - rSh, ruDir) / ruLenSq);
                    Vector2 cu = rSh + ruDir * tu;
                    float du = Vector2.Distance(p, cu);
                    float ru = Mathf.Lerp(1.36f, 1.18f, tu);

                    float tf = Mathf.Clamp01(Vector2.Dot(p - rEl, rfDir) / rfLenSq);
                    Vector2 cf = rEl + rfDir * tf;
                    float df = Vector2.Distance(p, cf);
                    float rf = Mathf.Lerp(1.18f, 1.00f, tf);

                    if (du > ru && df > rf) continue;

                    nearArmMask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, rearHiDir) : 0f;
                    if (side > 0.25f && off.magnitude > rUsed * 0.18f)
                        nearArmCols[x, y] = ColJacketHi;
                    else if (side < -0.25f && off.magnitude > rUsed * 0.18f)
                        nearArmCols[x, y] = ColJacketDark;
                    else
                        nearArmCols[x, y] = ColJacketBase;
                }
            }

            // Crisp 1px #121014 contour from elbow downward & outer rear sleeve; smooth blend at upper back shoulder
            for (int y = 24; y <= 39; y++)
            {
                for (int x = 22; x <= 29; x++)
                {
                    if (nearArmMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 23 && nx <= 28 && ny >= 25 && ny <= 38 && nearArmMask[nx, ny])
                        {
                            if (!(y >= 34 && x >= 27))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 25; y <= 38; y++)
                for (int x = 23; x <= 28; x++)
                    if (nearArmMask[x, y]) c.Set(x, y, nearArmCols[x, y]);

            // Bright Red Wrist Taping (#FF2A2A) at X=25..26, Y=25
            c.Set(24, 25, ColSeamOutline);
            c.Set(25, 25, ColWristTape);
            c.Set(26, 25, ColWristTape);
            c.Set(27, 25, ColSeamOutline);

            // Rear Right Hand Grip beside hip/thigh at X=25..26, Y=22..24
            var rHandMask = new bool[FrameSize, FrameSize];
            var rHandCols = new Color32[FrameSize, FrameSize];
            rHandMask[25, 24] = true; rHandCols[25, 24] = ColSkinBase;
            rHandMask[26, 24] = true; rHandCols[26, 24] = ColSkinHi;
            rHandMask[25, 23] = true; rHandCols[25, 23] = ColSkinBase;
            rHandMask[26, 23] = true; rHandCols[26, 23] = ColSkinHi;
            rHandMask[25, 22] = true; rHandCols[25, 22] = ColSkinShadow;
            rHandMask[26, 22] = true; rHandCols[26, 22] = ColSkinBase;

            for (int y = 21; y <= 25; y++)
            {
                for (int x = 24; x <= 27; x++)
                {
                    if (rHandMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 24 && nx <= 27 && ny >= 21 && ny <= 25 && rHandMask[nx, ny])
                        {
                            if (!(y == 25 && (x == 25 || x == 26)))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 21; y <= 25; y++)
                for (int x = 24; x <= 27; x++)
                    if (rHandMask[x, y]) c.Set(x, y, rHandCols[x, y]);

            // Twisted Wrist Forward-Downward 12px Sashimi Knife -> pointed tip at (39, 13)
            DrawForwardLowKnife(c);

            return c;
        }

        private static void DrawForwardLowKnife(PixelCanvas c)
        {
            // 1) Dark handle pommel behind/top of grip (25, 23) & crossguard ahead at (27, 21..22)
            c.Set(24, 23, ColGrip);
            c.Set(27, 22, ColGuard);
            c.Set(27, 21, ColGuard);

            // 2) Straight 12px Pointed Sashimi Blade angled diagonally forward-down toward (39, 13)
            // Base 2px thick section (spine #5C6878 + razor edge #FFFFFF)
            c.Set(28, 21, ColBladeMune);   c.Set(28, 20, ColBladeWhite);
            c.Set(29, 20, ColBladeMune);   c.Set(29, 19, ColBladeWhite);
            c.Set(30, 19, ColBladeMune);   c.Set(30, 18, ColBladeWhite);
            c.Set(31, 19, ColBladeMune);   c.Set(31, 18, ColBladeWhite);
            c.Set(32, 18, ColBladeMune);   c.Set(32, 17, ColBladeWhite);
            c.Set(33, 17, ColBladeMune);   c.Set(33, 16, ColBladeWhite);

            // Tapered razor point section (#C8D4E0 -> isolated pure white #FFFFFF tip at X=39, Y=13!)
            c.Set(34, 17, ColBladeSilver); c.Set(34, 16, ColBladeWhite);
            c.Set(35, 16, ColBladeSilver);
            c.Set(36, 15, ColBladeSilver);
            c.Set(37, 15, ColBladeWhite);
            c.Set(38, 14, ColBladeWhite);
            c.Set(39, 13, ColBladeWhite);
        }

        private static void PaintStraightTrouser(bool[,] mask, Color32[,] colors, Vector2 top, Vector2 bot,
            float rTop, float rBot, Color32 baseCol, Color32 hiCol, Vector2 highlightDir)
        {
            Vector2 ab = bot - top;
            float abLenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            Vector2 hDir = highlightDir.normalized;

            float maxR = Mathf.Max(rTop, rBot);
            int minX = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(top.x, bot.x) - maxR - 2));
            int maxX = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(top.x, bot.x) + maxR + 2));
            int minY = Mathf.Max(GroundY, Mathf.FloorToInt(Mathf.Min(top.y, bot.y) - maxR - 2));
            int maxY = Mathf.Min(21, Mathf.CeilToInt(Mathf.Max(top.y, bot.y) + maxR + 2));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 ap = new Vector2(x, y) - top;
                    float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / abLenSq);
                    Vector2 closest = top + ab * t;
                    float radius = Mathf.Lerp(rTop, rBot, t);
                    Vector2 offset = new Vector2(x, y) - closest;
                    if (offset.magnitude <= radius)
                    {
                        mask[x, y] = true;
                        float side = offset.sqrMagnitude > 0.001f ? Vector2.Dot(offset.normalized, hDir) : 0f;
                        colors[x, y] = (side > 0.35f && offset.magnitude > radius * 0.25f) ? hiCol : baseCol;
                    }
                }
            }
        }

        private static void CommitLegOutline(PixelCanvas c, bool[,] mask, Color32[,] colors, int maxY)
        {
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = GroundY; y <= maxY; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < FrameSize && ny >= GroundY && ny <= maxY && mask[nx, ny])
                        {
                            c.Set(x, y, ColOutline); // #121014 crisp trouser perimeter
                            break;
                        }
                    }
                }
            }

            for (int y = GroundY; y <= maxY; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (mask[x, y]) c.Set(x, y, colors[x, y]);
        }

        private static void PaintCapsule(bool[,] mask, Color32[,] colors, Vector2 a, Vector2 b, float radius,
            Color32 baseCol, Color32 hiCol, Vector2 highlightDir)
        {
            Vector2 ab = b - a;
            float abLenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            Vector2 hDir = highlightDir.normalized;

            int minX = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - radius - 2));
            int maxX = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + radius + 2));
            int minY = Mathf.Max(GroundY, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - radius - 2));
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
                        colors[x, y] = (side > 0.35f && offset.magnitude > radius * 0.28f) ? hiCol : baseCol;
                    }
                }
            }
        }

        private static void DrawCombatBoot(bool[,] mask, Color32[,] colors, int ankleX, int toeExtend)
        {
            for (int y = GroundY; y <= GroundY + 3; y++)
            {
                int left = ankleX - 1;
                int right = ankleX + (y <= GroundY + 1 ? toeExtend : toeExtend - 1);
                if (y == GroundY + 3) { left = ankleX - 1; right = ankleX + 1; }
                for (int x = left; x <= right; x++)
                {
                    if (x <= 0 || x >= FrameSize - 1) continue;
                    mask[x, y] = true;
                    if (y == GroundY + 2 && x >= ankleX + 1 && x <= right - 1)
                        colors[x, y] = ColBootHi;
                    else
                        colors[x, y] = ColBootBase;
                }
            }
        }

        private static void CommitWithOutline(PixelCanvas c, bool[,] mask, Color32[,] colors)
        {
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = GroundY; y < FrameSize; y++)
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
                            c.Set(x, y, ColOutline);
                            break;
                        }
                    }
                }
            }

            for (int y = GroundY; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (mask[x, y]) c.Set(x, y, colors[x, y]);
        }

        private static PixelCanvas LoadCrowIdleFrame0(string absPath)
        {
            byte[] bytes = File.ReadAllBytes(absPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes, false);
            var all = tex.GetPixels32();
            var c = new PixelCanvas();
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (all[y * tex.width + x].a > 10)
                        c.Set(x, y, all[y * tex.width + x]);
            UnityEngine.Object.DestroyImmediate(tex);
            return c;
        }

        private static void BuildComparisonPreview(PixelCanvas crowF0, PixelCanvas knife, string absPreviewPath)
        {
            var tex = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(28, 32, 42, 255);
            Color32 bgB = new Color32(36, 41, 53, 255);
            Color32 floorSub = new Color32(18, 22, 30, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crowDashed = new Color32(100, 225, 255, 255);
            Color32 knifeDashed = new Color32(255, 100, 100, 255);
            Color32 divCol = new Color32(100, 116, 145, 255);
            Color32 tickCol = new Color32(235, 245, 255, 255);

            int groundYPreview = GroundY * PreviewScale;
            int crowCrownPreview = crowF0.MaxY() * PreviewScale + (PreviewScale - 1);
            int knifeCrownPreview = knife.MaxY() * PreviewScale + (PreviewScale - 1);
            int halfW = FrameSize * PreviewScale;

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

                    if (x < halfW && y == crowCrownPreview && (x / 8) % 2 == 0)
                        col = crowDashed;
                    if (x >= halfW && y == crowCrownPreview && (x / 12) % 3 == 0)
                        col = new Color32(100, 225, 255, 130);

                    if (x >= halfW && y == knifeCrownPreview && (x / 8) % 2 == 0)
                        col = knifeDashed;

                    int localX = x % halfW;
                    if (y < groundYPreview && (localX == 32 * PreviewScale || localX == 32 * PreviewScale + 1))
                        col = tickCol;

                    if (x == halfW)
                        col = divCol;

                    tex.SetPixel(x, y, col);
                }
            }

            StampScaledCanvas(tex, crowF0, 0);
            StampScaledCanvas(tex, knife, halfW);

            DrawPixelWord(tex, 8, PreviewHeight - 8, "CROW", 2, crowDashed);
            DrawPixelWord(tex, halfW + 8, PreviewHeight - 8, "KNIFE", 2, knifeDashed);

            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void StampScaledCanvas(Texture2D tex, PixelCanvas canvas, int offsetX)
        {
            for (int sy = 0; sy < FrameSize; sy++)
            {
                for (int sx = 0; sx < FrameSize; sx++)
                {
                    Color32 src = canvas.Get(sx, sy);
                    if (src.a == 0) continue;
                    int bx = offsetX + sx * PreviewScale;
                    int by = sy * PreviewScale;
                    for (int oy = 0; oy < PreviewScale; oy++)
                        for (int ox = 0; ox < PreviewScale; ox++)
                            tex.SetPixel(bx + ox, by + oy, src);
                }
            }
        }

        private static void DrawPixelWord(Texture2D tex, int x0, int yTop, string word, int scale, Color32 col)
        {
            int curX = x0;
            foreach (char ch in word)
            {
                string[] rows = GetGlyph3x5(ch);
                for (int r = 0; r < rows.Length; r++)
                    for (int c = 0; c < rows[r].Length; c++)
                        if (rows[r][c] == '1')
                            for (int sy = 0; sy < scale; sy++)
                                for (int sx = 0; sx < scale; sx++)
                                    tex.SetPixel(curX + c * scale + sx, yTop - r * scale - sy, col);
                curX += 4 * scale;
            }
        }

        private static string[] GetGlyph3x5(char ch) => ch switch
        {
            'C' => new[] { "111", "100", "100", "100", "111" },
            'R' => new[] { "110", "101", "110", "101", "101" },
            'O' => new[] { "111", "101", "101", "101", "111" },
            'W' => new[] { "101", "101", "111", "111", "101" },
            'K' => new[] { "101", "101", "110", "101", "101" },
            'N' => new[] { "101", "111", "111", "101", "101" },
            'I' => new[] { "111", "010", "010", "010", "111" },
            'F' => new[] { "111", "100", "110", "100", "100" },
            'E' => new[] { "111", "100", "110", "100", "111" },
            _ => new[] { "000", "000", "000", "000", "000" }
        };

        private static void ConfigureSingleSpriteImporter(string assetPath)
        {
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) throw new InvalidOperationException($"Missing TextureImporter for {assetPath}");

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = 64f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteAlignment = (int)SpriteAlignment.BottomCenter;
            settings.spritePivot = new Vector2(0.5f, 0f);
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
