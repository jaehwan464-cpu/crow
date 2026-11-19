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
        private const int GroundY = 0;                                 // Grounded boot contact row Y=0

        private const string CrowIdlePath = "Assets/Sprites/Crow/Sheets/CROW_Idle.png";
        private const string OutputSpritePath = "Assets/Sprites/Enemies/Knife/enemy_knife_clean_64.png";
        private const string OutputPreviewPath = "Assets/Sprites/Enemies/Knife/preview_knife_new_v2.png";

        // Unified Noir Outlines (#121014 / #141215)
        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);       // #121014
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255);   // #141215

        // Sleek Swept-Back Street Wolfcut Hair (#1F1B20 base, #38313B crown gloss, #141215 outline)
        private static readonly Color32 ColHairBase = new Color32(31, 27, 32, 255);      // #1F1B20
        private static readonly Color32 ColHairHi = new Color32(56, 49, 59, 255);        // #38313B

        // Sharp Cold Noir Side Profile (#D4A184 base, #966850 chin/under-eye shadow, #E6E6E6 1px sclera, #141215 pupil)
        private static readonly Color32 ColSkinBase = new Color32(212, 161, 132, 255);   // #D4A184
        private static readonly Color32 ColSkinShadow = new Color32(150, 104, 80, 255);  // #966850
        private static readonly Color32 ColSkinHi = new Color32(228, 182, 155, 255);
        private static readonly Color32 ColEyePupil = new Color32(20, 18, 21, 255);      // #141215
        private static readonly Color32 ColEyeWhite = new Color32(230, 230, 230, 255);   // #E6E6E6

        // Dark Charcoal Inner Tee (#1E2026) & Vivid Red Wrist Taping (#FF2A2A)
        private static readonly Color32 ColInnerTee = new Color32(30, 32, 38, 255);      // #1E2026
        private static readonly Color32 ColInnerTeeHi = new Color32(44, 48, 58, 255);
        private static readonly Color32 ColWristTape = new Color32(255, 42, 42, 255);    // #FF2A2A

        // Cropped Dark Crimson Blouson Jacket (#5E0F17 base, #851A24 highlight, #33050A deep crease)
        private static readonly Color32 ColJacketDark = new Color32(51, 5, 10, 255);     // #33050A
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);    // #5E0F17
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);     // #851A24

        // Slim Dark Charcoal Cargo Pants (#191C24 base, #292E3B highlight, #101217 deep shadow) & Heavy Combat Boots
        private static readonly Color32 ColPantsDark = new Color32(16, 18, 23, 255);     // #101217
        private static readonly Color32 ColPantsBase = new Color32(25, 28, 36, 255);     // #191C24
        private static readonly Color32 ColPantsHi = new Color32(41, 46, 59, 255);       // #292E3B
        private static readonly Color32 ColBootBase = new Color32(17, 19, 24, 255);      // #111318
        private static readonly Color32 ColBootHi = new Color32(41, 46, 59, 255);

        // 12px Sashimi Knife (Tsuka #1A1618 -> Guard #3D4652 -> Mune #5C6878 -> Body #C8D4E0 -> Razor Edge #FFFFFF)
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
            // LAYER 1: Straight-Kneed Wide A-Stance Cargo Pants & Heavy Combat Boots (Y=0..27)
            // Back boot grounded X=21..26, Front boot grounded X=36..41; clean open background triangle
            // -----------------------------------------------------------------
            var legMask = new bool[FrameSize, FrameSize];
            var legCols = new Color32[FrameSize, FrameSize];

            // Back leg (left side): straight line from hip (28.2, 27) to grounded boot X=21..26 (no knee bend)
            PaintStraightTrouser(legMask, legCols, new Vector2(28.2f, 27.0f), new Vector2(24.5f, 4.0f), 2.02f, 1.72f,
                ColPantsDark, ColPantsBase, new Vector2(0.85f, 0.1f));
            DrawExactCombatBoot(legMask, legCols, xMin: 21, xMax: 26, toeRight: true);

            // Front leg (right side): straight A-stance stride from hip (32.8, 27) to grounded boot X=36..41
            PaintStraightTrouser(legMask, legCols, new Vector2(32.8f, 27.0f), new Vector2(37.8f, 4.0f), 2.06f, 1.78f,
                ColPantsBase, ColPantsHi, new Vector2(0.95f, 0.15f));
            DrawExactCombatBoot(legMask, legCols, xMin: 36, xMax: 41, toeRight: true);

            CommitLegOutline(c, legMask, legCols, maxY);

            // Deep #101217 crotch/inner thigh shadow + crisp front thigh highlight crease
            if (maxY >= 24)
            {
                c.Set(29, 24, ColPantsDark);
                c.Set(30, 24, ColPantsDark);
                c.Set(31, 24, ColPantsDark);
            }
            if (maxY >= 25)
            {
                c.Set(30, 25, ColPantsDark);
                c.Set(31, 25, ColPantsDark);
            }
            c.Set(35, 16, ColPantsHi);
            c.Set(36, 15, ColPantsDark);
            c.Set(37, 14, ColPantsHi);
        }

        private static PixelCanvas RenderEnemyKnifeHunchedPose()
        {
            var c = new PixelCanvas();

            RenderStandingLegs(c, maxY: 27);

            // -----------------------------------------------------------------
            // LAYER 2: Arrogant Weight-Back Cropped Blouson Torso (Y=27..43, 3/4 Right-Facing)
            // Broad popped-collar blouson (#5E0F17/#851A24/#33050A), #1E2026 inner tee, #B8C4D0 2px buckle at Y=27
            // -----------------------------------------------------------------
            var torsoMask = new bool[FrameSize, FrameSize];
            var torsoCols = new Color32[FrameSize, FrameSize];
            Color32 colSilverBuckle = new Color32(184, 196, 208, 255); // #B8C4D0

            for (int y = 27; y <= 43; y++)
            {
                // Weight leaned slightly back over back leg: waist 28..35, chest proud 26..36, sloped shoulders 27..34
                int leftX = y <= 29 ? 28 : (y <= 34 ? 27 : (y <= 40 ? 26 : (y == 41 ? 27 : 28)));
                int rightX = y <= 28 ? 35 : (y <= 33 ? 35 : (y <= 39 ? 36 : (y <= 41 ? 35 : 33)));
                if (y == 43) { leftX = 28; rightX = 32; }

                for (int x = leftX; x <= rightX; x++)
                {
                    torsoMask[x, y] = true;

                    // Cropped blouson belt at Y=27 with centered 2px silver buckle (#B8C4D0)
                    if (y == 27)
                    {
                        torsoCols[x, y] = (x == 31 || x == 32) ? colSilverBuckle : ColBootBase;
                        continue;
                    }

                    // Open front dark charcoal inner T-shirt (#1E2026) on 3/4 right chest
                    bool inInnerTee = (y >= 34 && y <= 42 && (x == 32 || x == 33 || (y >= 37 && y <= 40 && x == 34))) ||
                                      (y >= 28 && y <= 33 && (x == 33 || (y >= 31 && x == 32)));
                    if (inInnerTee)
                    {
                        torsoCols[x, y] = (y >= 36 && x == 33) ? ColInnerTeeHi : ColInnerTee;
                    }
                    else if (x == leftX || (y >= 31 && x == 31) || (y <= 30 && x == 32) || y == 28)
                    {
                        torsoCols[x, y] = ColJacketDark; // Deep crimson crease shadow (#33050A)
                    }
                    else if (x == rightX || (y >= 38 && x <= leftX + 3) || (y >= 36 && x >= rightX - 1))
                    {
                        torsoCols[x, y] = ColJacketHi;   // Shoulder & lapel highlight (#851A24)
                    }
                    else
                    {
                        torsoCols[x, y] = ColJacketBase; // Base dark crimson blouson (#5E0F17)
                    }
                }
            }
            // Popped blouson collar wrapping rear & side of neck
            torsoMask[27, 44] = true; torsoCols[27, 44] = ColJacketDark;
            torsoMask[28, 44] = true; torsoCols[28, 44] = ColJacketHi;
            torsoMask[29, 44] = true; torsoCols[29, 44] = ColJacketBase;
            torsoMask[28, 45] = true; torsoCols[28, 45] = ColJacketHi;
            torsoMask[34, 42] = true; torsoCols[34, 42] = ColJacketHi;
            CommitWithOutline(c, torsoMask, torsoCols);

            // -----------------------------------------------------------------
            // LAYER 3 (FRONT RIGHT-SIDE ARM - LOWERED RELAXED KNIFE ARM):
            // Shoulder (35, 41) -> relaxed hang along outer hip/thigh to Hand (36..37, 24..25) + 2px #FF2A2A Wrist Tape
            // Steep 12px Sashimi Knife angles down-right (37, 23) -> (43, 13) completely clear of front thigh!
            // -----------------------------------------------------------------
            var frontArmMask = new bool[FrameSize, FrameSize];
            var frontArmCols = new Color32[FrameSize, FrameSize];

            Vector2 fSh = new Vector2(35.2f, 40.5f);
            Vector2 fEl = new Vector2(36.8f, 33.2f);
            Vector2 fWr = new Vector2(36.5f, 26.8f);
            Vector2 sideHiDir = new Vector2(0.90f, 0.35f).normalized;

            Vector2 uDir = fEl - fSh;
            float uLenSq = Mathf.Max(0.0001f, Vector2.Dot(uDir, uDir));
            Vector2 fDir = fWr - fEl;
            float fLenSq = Mathf.Max(0.0001f, Vector2.Dot(fDir, fDir));

            for (int y = 26; y <= 41; y++)
            {
                for (int x = 34; x <= 39; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float tu = Mathf.Clamp01(Vector2.Dot(p - fSh, uDir) / uLenSq);
                    Vector2 cu = fSh + uDir * tu;
                    float du = Vector2.Distance(p, cu);
                    float ru = Mathf.Lerp(1.32f, 1.12f, tu);

                    float tf = Mathf.Clamp01(Vector2.Dot(p - fEl, fDir) / fLenSq);
                    Vector2 cf = fEl + fDir * tf;
                    float df = Vector2.Distance(p, cf);
                    float rf = Mathf.Lerp(1.12f, 0.96f, tf);

                    if (du > ru && df > rf) continue;

                    frontArmMask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, sideHiDir) : 0f;
                    if (side > 0.22f && off.magnitude > rUsed * 0.15f)
                        frontArmCols[x, y] = ColJacketHi;
                    else if (side < -0.25f && off.magnitude > rUsed * 0.18f)
                        frontArmCols[x, y] = ColJacketDark;
                    else
                        frontArmCols[x, y] = ColJacketBase;
                }
            }

            // Preserve chest/tee clean above Y=36
            for (int y = 37; y <= 41; y++)
            {
                frontArmMask[34, y] = false;
                frontArmMask[35, y] = false;
            }

            int[] sdx = { -1, 1, 0, 0 };
            int[] sdy = { 0, 0, -1, 1 };
            for (int y = 25; y <= 42; y++)
            {
                for (int x = 33; x <= 40; x++)
                {
                    if (frontArmMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 34 && nx <= 39 && ny >= 26 && ny <= 41 && frontArmMask[nx, ny])
                        {
                            if (!(x <= 35 && y >= 38))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 26; y <= 41; y++)
                for (int x = 34; x <= 39; x++)
                    if (frontArmMask[x, y]) c.Set(x, y, frontArmCols[x, y]);

            // Red Wrist Taping (#FF2A2A, 2px) at X=36..37, Y=26
            c.Set(35, 26, ColSeamOutline);
            c.Set(36, 26, ColWristTape);
            c.Set(37, 26, ColWristTape);
            c.Set(38, 26, ColSeamOutline);

            // Lowered Front Knife Hand at pelvis/outer thigh side (X=36..37, Y=24..25)
            var fHandMask = new bool[FrameSize, FrameSize];
            var fHandCols = new Color32[FrameSize, FrameSize];
            fHandMask[36, 25] = true; fHandCols[36, 25] = ColSkinBase;
            fHandMask[37, 25] = true; fHandCols[37, 25] = ColSkinHi;
            fHandMask[36, 24] = true; fHandCols[36, 24] = ColSkinShadow;
            fHandMask[37, 24] = true; fHandCols[37, 24] = ColSkinBase;

            for (int y = 23; y <= 26; y++)
            {
                for (int x = 35; x <= 38; x++)
                {
                    if (fHandMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 35 && nx <= 38 && ny >= 23 && ny <= 26 && fHandMask[nx, ny])
                        {
                            if (!(y == 26 && (x == 36 || x == 37)))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 23; y <= 26; y++)
                for (int x = 35; x <= 38; x++)
                    if (fHandMask[x, y]) c.Set(x, y, fHandCols[x, y]);

            // 12px Sharp Silver/White Sashimi Knife angled steeply down-forward into empty air: (37,23) -> (43,13)
            DrawSteepForwardOuterKnife(c);

            // -----------------------------------------------------------------
            // LAYER 4: 7.5-Head Small-Head Street Wolfcut (Y=45..54, 9px) & Arrogant Sneer Profile
            // Bangs sharply over brow, spiky back wolfcut, subtly lifted chin glaring down at target
            // -----------------------------------------------------------------
            string[] headGrid =
            {
                "....OOOOO....", // y=54 (crown Y=54px!)
                "...OHLLLHO...", // y=53 (swept top gloss #38313B)
                "..OHHHLHHHO..", // y=52 (sleek swept-back hair line)
                ".OHHHHHHHHH..", // y=51 (sharp bang swooping over brow) -> capped right below!
                "OHHHHHHSOOO..", // y=50 (spiky nape + dark brow ridge)
                ".OHHHHDSSWOO.", // y=49 (1px sclera #E6E6E6 + 1px dark pupil #141215)
                "OHHHHHSSSSSO.", // y=48 (clean cheek + 1px pointed noir nose tip + wolfcut nape spike)
                ".OHHODSSSSO..", // y=47 (closed taut upper lip under nose)
                "..OHODSSSDO..", // y=46 (wolfcut tail tucked cleanly to collar, lifted angular jaw)
                "....OODDDDO..", // y=45 (sharp chin bottom)
                ".....ODDSO...", // y=44 (2px revealed neck above popped collar)
                ".....ODSSO...", // y=43 (2px neck base meeting open collar)
            };
            headGrid[3] = ".OHHHHHHHHO.."; // y=51 clean sharp bang overhang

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
                        'O' => ColSeamOutline,
                        'H' => ColHairBase,
                        'L' => ColHairHi,
                        'S' => ColSkinBase,
                        'D' => ColSkinShadow,
                        'W' => ColEyeWhite,
                        _ => default
                    };
                    c.Set(gx, gy, col32);
                }
            }

            // -----------------------------------------------------------------
            // LAYER 5 (BACK/LEFT ARM - HAND TUCKED INTO SIDE TROUSER POCKET X=27, Y=26):
            // Shoulder (26, 41) -> Back Elbow (23, 33) -> Forearm forward into Side Pocket (27, 26)
            // Exposes 1~2px #FF2A2A wrist taping at pocket mouth; crisp open gap between back elbow and waist!
            // -----------------------------------------------------------------
            var pocketArmMask = new bool[FrameSize, FrameSize];
            var pocketArmCols = new Color32[FrameSize, FrameSize];

            Vector2 rSh = new Vector2(26.2f, 40.2f);
            Vector2 rEl = new Vector2(23.2f, 33.0f);
            Vector2 rWr = new Vector2(26.6f, 26.8f);
            Vector2 rearHiDir = new Vector2(-0.85f, 0.45f).normalized;

            Vector2 ruDir = rEl - rSh;
            float ruLenSq = Mathf.Max(0.0001f, Vector2.Dot(ruDir, ruDir));
            Vector2 rfDir = rWr - rEl;
            float rfLenSq = Mathf.Max(0.0001f, Vector2.Dot(rfDir, rfDir));

            for (int y = 26; y <= 41; y++)
            {
                for (int x = 21; x <= 28; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float tu = Mathf.Clamp01(Vector2.Dot(p - rSh, ruDir) / ruLenSq);
                    Vector2 cu = rSh + ruDir * tu;
                    float du = Vector2.Distance(p, cu);
                    float ru = Mathf.Lerp(1.36f, 1.15f, tu);

                    float tf = Mathf.Clamp01(Vector2.Dot(p - rEl, rfDir) / rfLenSq);
                    Vector2 cf = rEl + rfDir * tf;
                    float df = Vector2.Distance(p, cf);
                    float rf = Mathf.Lerp(1.15f, 0.98f, tf);

                    if (du > ru && df > rf) continue;

                    pocketArmMask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, rearHiDir) : 0f;
                    if (side > 0.22f && off.magnitude > rUsed * 0.15f)
                        pocketArmCols[x, y] = ColJacketHi;
                    else if (side < -0.25f && off.magnitude > rUsed * 0.18f)
                        pocketArmCols[x, y] = ColJacketDark;
                    else
                        pocketArmCols[x, y] = ColJacketBase;
                }
            }

            // Leave 1px clean open breathing gap between back waist (X=28) and elbow inner contour (X<=25 at y=30..34)
            for (int y = 30; y <= 35; y++)
            {
                pocketArmMask[26, y] = false;
                pocketArmMask[27, y] = false;
            }

            for (int y = 25; y <= 42; y++)
            {
                for (int x = 20; x <= 29; x++)
                {
                    if (pocketArmMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 21 && nx <= 28 && ny >= 26 && ny <= 41 && pocketArmMask[nx, ny])
                        {
                            if (!(y >= 38 && x >= 27))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 26; y <= 41; y++)
                for (int x = 21; x <= 28; x++)
                    if (pocketArmMask[x, y]) c.Set(x, y, pocketArmCols[x, y]);

            // Side Trouser Pocket Entrance (X=27, Y=26) + 1~2px Red Wrist Taping (#FF2A2A) peeking in!
            c.Set(26, 26, ColWristTape);
            c.Set(27, 26, ColWristTape);
            c.Set(27, 25, ColSeamOutline); // Crisp trouser pocket slit concealing tucked hand
            c.Set(28, 25, ColSeamOutline);
            c.Set(26, 25, ColPantsDark);

            return c;
        }

        private static void DrawSteepForwardOuterKnife(PixelCanvas c)
        {
            // 1) Dark handle pommel behind upper grip (35, 25) & steel crossguard below fist (37..38, 23)
            c.Set(35, 25, ColGrip);
            c.Set(37, 23, ColGuard);
            c.Set(38, 23, ColGuard);

            // 2) Steep 12px Pointed Sashimi Blade extending into clean empty air outside front leg: (37,23) -> (43,13)
            // Spine (#5C6878) on inner/back side, gleaming pure white cutting edge (#FFFFFF) facing forward (+X)
            c.Set(38, 22, ColBladeMune);   c.Set(39, 22, ColBladeWhite);
            c.Set(38, 21, ColBladeMune);   c.Set(39, 21, ColBladeWhite);
            c.Set(39, 20, ColBladeMune);   c.Set(40, 20, ColBladeWhite);
            c.Set(39, 19, ColBladeMune);   c.Set(40, 19, ColBladeWhite);
            c.Set(40, 18, ColBladeMune);   c.Set(41, 18, ColBladeWhite);
            c.Set(40, 17, ColBladeSilver); c.Set(41, 17, ColBladeWhite);
            c.Set(41, 16, ColBladeSilver); c.Set(42, 16, ColBladeWhite);
            c.Set(42, 15, ColBladeSilver);
            c.Set(42, 14, ColBladeWhite);
            c.Set(43, 13, ColBladeWhite);  // Isolated 1px razor-sharp point at (43, 13)!
        }

        private static void DrawExactCombatBoot(bool[,] mask, Color32[,] colors, int xMin, int xMax, bool toeRight)
        {
            for (int y = GroundY; y <= GroundY + 3; y++)
            {
                int left = xMin;
                int right = y <= GroundY + 1 ? xMax : (y == GroundY + 2 ? xMax - 1 : xMin + 2);
                if (!toeRight)
                {
                    left = y <= GroundY + 1 ? xMin : xMin + 1;
                    right = xMax;
                }
                for (int x = left; x <= right; x++)
                {
                    if (x <= 0 || x >= FrameSize - 1) continue;
                    mask[x, y] = true;
                    if (y == GroundY + 2 && x >= left + 1 && x <= right - 1)
                        colors[x, y] = ColBootHi;
                    else
                        colors[x, y] = ColBootBase;
                }
            }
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
            int maxY = Mathf.Min(27, Mathf.CeilToInt(Mathf.Max(top.y, bot.y) + maxR + 2));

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

            const int previewFloorRow = 1; // Visual sub-floor margin inside preview sheet only
            int crowFootOffset = previewFloorRow - crowF0.MinY();
            int groundYPreview = previewFloorRow * PreviewScale;
            int crowCrownPreview = (crowF0.MaxY() + crowFootOffset) * PreviewScale + (PreviewScale - 1);
            int knifeCrownPreview = (knife.MaxY() + previewFloorRow) * PreviewScale + (PreviewScale - 1);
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

            StampScaledCanvas(tex, crowF0, 0, crowFootOffset);
            StampScaledCanvas(tex, knife, halfW, previewFloorRow);

            DrawPixelWord(tex, 8, PreviewHeight - 4, "CROW", 2, crowDashed);
            DrawPixelWord(tex, halfW + 8, PreviewHeight - 4, "THUG", 2, knifeDashed);

            tex.Apply();
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex);
        }

        private static void StampScaledCanvas(Texture2D tex, PixelCanvas canvas, int offsetX, int offsetSpriteY)
        {
            for (int sy = 0; sy < FrameSize; sy++)
            {
                int destSy = sy + offsetSpriteY;
                if (destSy < 0 || destSy >= FrameSize) continue;
                for (int sx = 0; sx < FrameSize; sx++)
                {
                    Color32 src = canvas.Get(sx, sy);
                    if (src.a == 0) continue;
                    int bx = offsetX + sx * PreviewScale;
                    int by = destSy * PreviewScale;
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
            'T' => new[] { "111", "010", "010", "010", "010" },
            'H' => new[] { "101", "101", "111", "101", "101" },
            'U' => new[] { "101", "101", "101", "101", "111" },
            'G' => new[] { "111", "100", "101", "101", "111" },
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
