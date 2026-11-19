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

        // Universal deep outline matching CROW_Idle style (#00010E) & #141215 seam outline
        private static readonly Color32 ColOutline = new Color32(0, 1, 14, 255);
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255); // #141215

        // Messy Dark-Brown Human Hair
        private static readonly Color32 ColHairBase = new Color32(30, 26, 29, 255);      // #1E1A1D
        private static readonly Color32 ColHairHi = new Color32(56, 48, 54, 255);        // #383036

        // Bare Human Skin & Sharp Facial Features (preserved from v2)
        private static readonly Color32 ColSkinBase = new Color32(217, 167, 139, 255);   // #D9A78B
        private static readonly Color32 ColSkinShadow = new Color32(168, 121, 96, 255);  // #A87960
        private static readonly Color32 ColSkinDeep = new Color32(140, 88, 66, 255);     // #8C5842
        private static readonly Color32 ColMouth = new Color32(110, 62, 46, 255);        // #6E3E2E
        private static readonly Color32 ColSkinHi = new Color32(236, 192, 166, 255);
        private static readonly Color32 ColEyePupil = new Color32(18, 16, 20, 255);      // #121014
        private static readonly Color32 ColEyeWhite = new Color32(242, 242, 242, 255);   // #F2F2F2

        // Vivid Red Gameplay Visual Accents (Inner T-shirt collar & wrist taping)
        private static readonly Color32 ColRedBright = new Color32(255, 42, 42, 255);    // #FF2A2A
        private static readonly Color32 ColRedShadow = new Color32(184, 24, 32, 255);    // #B81820

        // Moody Dark Crimson Jacket
        private static readonly Color32 ColJacketDark = new Color32(66, 8, 14, 255);     // #42080E
        private static readonly Color32 ColJacketBase = new Color32(107, 18, 26, 255);   // #6B121A
        private static readonly Color32 ColJacketHi = new Color32(143, 29, 39, 255);     // #8F1D27

        // Slim Charcoal Cargo Pants & Combat Boots
        private static readonly Color32 ColPantsDark = new Color32(16, 18, 24, 255);
        private static readonly Color32 ColPantsBase = new Color32(27, 30, 38, 255);     // #1B1E26
        private static readonly Color32 ColPantsHi = new Color32(46, 51, 64, 255);
        private static readonly Color32 ColBootBase = new Color32(17, 19, 24, 255);      // #111318
        private static readonly Color32 ColBootHi = new Color32(52, 58, 74, 255);

        // Combat Sashimi Knife (Tsuka #1A1618 -> Guard #3D4652 -> Mune #5C6878 -> Taper #DCE6F0 -> Tip #FFFFFF)
        private static readonly Color32 ColGrip = new Color32(26, 22, 24, 255);          // #1A1618
        private static readonly Color32 ColGuard = new Color32(61, 70, 82, 255);         // #3D4652
        private static readonly Color32 ColBladeMune = new Color32(92, 104, 120, 255);   // #5C6878
        private static readonly Color32 ColBladeSilver = new Color32(220, 230, 240, 255); // #DCE6F0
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

        public static string Generate()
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

            BuildComparisonPreview(crowF0, knife, Path.Combine(projectRoot, OutputPreviewPath));

            AssetDatabase.Refresh();
            ConfigureSingleSpriteImporter(OutputSpritePath);
            ConfigurePreviewImporter(OutputPreviewPath);
            AssetDatabase.SaveAssets();

            var importer = AssetImporter.GetAtPath(OutputSpritePath) as TextureImporter;
            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated enemy_knife_clean_64 v3 & preview_knife_base_v3 | " +
                   $"CROW_F0:Y=[{crowF0.MinY()}..{crowF0.MaxY()}],X=[{crowF0.MinX()}..{crowF0.MaxX()}] | " +
                   $"KNIFE:Y=[{knife.MinY()}..{knife.MaxY()}],X=[{knife.MinX()}..{knife.MaxX()}] | " +
                   $"PPU={(importer != null ? importer.spritePixelsPerUnit : 0)}, SceneDirty={dirty}";
        }

        private static PixelCanvas RenderEnemyKnifeHunchedPose()
        {
            var c = new PixelCanvas();

            // -----------------------------------------------------------------
            // LAYER 1: Wide Hunched Combat Stance — Bent Knees & Lowered Center of Gravity
            // Pelvis lowered to y=20.5 (head crown lands at Y=51..52px), wide stride x=22..40
            // -----------------------------------------------------------------
            var legMask = new bool[FrameSize, FrameSize];
            var legCols = new Color32[FrameSize, FrameSize];

            // Back leg (left side): braced wide back for explosive forward lunge
            PaintCapsule(legMask, legCols, new Vector2(28.5f, 20.5f), new Vector2(25.5f, 11.5f), 2.0f,
                ColPantsDark, ColPantsBase, new Vector2(0.8f, 0.2f));
            PaintCapsule(legMask, legCols, new Vector2(25.5f, 11.5f), new Vector2(23.5f, 5.0f), 1.8f,
                ColPantsDark, ColPantsBase, new Vector2(0.8f, 0.2f));
            DrawCombatBoot(legMask, legCols, ankleX: 23, toeExtend: 3);

            // Front leg (right side): knee pushed cleanly forward & bent
            PaintCapsule(legMask, legCols, new Vector2(32.5f, 20.5f), new Vector2(37.5f, 11.5f), 2.1f,
                ColPantsBase, ColPantsHi, new Vector2(0.9f, 0.2f));
            PaintCapsule(legMask, legCols, new Vector2(37.5f, 11.5f), new Vector2(36.0f, 5.0f), 1.85f,
                ColPantsBase, ColPantsHi, new Vector2(0.9f, 0.2f));
            DrawCombatBoot(legMask, legCols, ankleX: 35, toeExtend: 4);

            CommitWithOutline(c, legMask, legCols);

            // Subtle cargo pocket crease on bent front thigh
            c.Set(36, 14, ColPantsHi);
            c.Set(37, 13, ColPantsDark);

            // -----------------------------------------------------------------
            // LAYER 2: +10° Forward-Hunched Slim Crimson Open Jacket + Red Inner V-Neck Tee
            // Waist anchored at y=20, shoulders leaned +3.3px forward (+10 deg) at y=39
            // -----------------------------------------------------------------
            var torsoMask = new bool[FrameSize, FrameSize];
            var torsoCols = new Color32[FrameSize, FrameSize];
            float tan10 = Mathf.Tan(10f * Mathf.Deg2Rad); // ~0.1763

            for (int y = 20; y <= 39; y++)
            {
                float t = (y - 20f) / 19f;
                int shiftX = Mathf.RoundToInt((y - 20f) * tan10); // 0px at waist -> +3px forward at upper chest
                int leftX = Mathf.RoundToInt(Mathf.Lerp(27f, 26f, t)) + shiftX;
                int rightX = Mathf.RoundToInt(Mathf.Lerp(34f, 35f, t)) + shiftX;
                if (y == 39) { leftX += 1; rightX -= 1; }

                int centerX = 31 + shiftX;
                for (int x = leftX; x <= rightX; x++)
                {
                    torsoMask[x, y] = true;

                    // Dark waist belt at y=20..21
                    if (y == 20 || (y == 21 && x >= leftX + 1 && x <= rightX - 1))
                    {
                        torsoCols[x, y] = (x == centerX && y == 21) ? ColGuard : ColBootBase;
                        continue;
                    }

                    // Vivid Red V-neck inner T-shirt inside hunched jacket lapels
                    int relX = x - centerX;
                    bool inInnerTee = (y >= 36 && relX >= -1 && relX <= 2) ||
                                      (y >= 32 && y < 36 && relX >= 0 && relX <= 2) ||
                                      (y >= 29 && y < 32 && relX == 1);
                    if (inInnerTee)
                    {
                        torsoCols[x, y] = (y >= 34 && relX >= 0) ? ColRedBright : ColRedShadow;
                    }
                    else if (x == leftX || (y >= 31 && (relX == -1 || relX == 3)))
                    {
                        torsoCols[x, y] = ColJacketDark;
                    }
                    else if ((y >= 37 && x <= leftX + 3) || x == rightX)
                    {
                        torsoCols[x, y] = ColJacketHi;
                    }
                    else
                    {
                        torsoCols[x, y] = ColJacketBase;
                    }
                }
            }
            CommitWithOutline(c, torsoMask, torsoCols);

            // -----------------------------------------------------------------
            // LAYER 3 (LEAD ARM): Articulated 2-Segment Lead Guard (Non-Parallel with Knife)
            // Upper Arm: shoulder (36, 38) -> elbow (40, 31)
            // Forearm: elbow (40, 31) bends gently forward -> wrist (45, 29) -> probing hand tip (48, 27)
            // -----------------------------------------------------------------
            var farArmMask = new bool[FrameSize, FrameSize];
            var farArmCols = new Color32[FrameSize, FrameSize];

            Vector2 shPos = new Vector2(36.8f, 37.4f);
            Vector2 elPos = new Vector2(40.0f, 31.0f);
            Vector2 wrPos = new Vector2(44.5f, 29.0f);
            Vector2 hiDirUpper = new Vector2(0.82f, 0.57f).normalized;
            Vector2 hiDirFore = new Vector2(0.32f, 0.95f).normalized;

            Vector2 uDir = elPos - shPos;
            float uLenSq = Mathf.Max(0.0001f, Vector2.Dot(uDir, uDir));
            Vector2 fDir = wrPos - elPos;
            float fLenSq = Mathf.Max(0.0001f, Vector2.Dot(fDir, fDir));

            for (int y = 27; y <= 39; y++)
            {
                for (int x = 36; x <= 46; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float tu = Mathf.Clamp01(Vector2.Dot(p - shPos, uDir) / uLenSq);
                    Vector2 cu = shPos + uDir * tu;
                    float du = Vector2.Distance(p, cu);
                    float ru = Mathf.Lerp(1.42f, 1.15f, tu);

                    float tf = Mathf.Clamp01(Vector2.Dot(p - elPos, fDir) / fLenSq);
                    Vector2 cf = elPos + fDir * tf;
                    float df = Vector2.Distance(p, cf);
                    float rf = Mathf.Lerp(1.15f, 0.88f, tf);

                    bool inUpper = du <= ru;
                    bool inFore = df <= rf;
                    if (!inUpper && !inFore) continue;

                    farArmMask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;
                    Vector2 hDir = (du / ru <= df / rf) ? hiDirUpper : hiDirFore;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, hDir) : 0f;
                    if (side > 0.28f && off.magnitude > rUsed * 0.22f)
                        farArmCols[x, y] = ColJacketHi;       // #8F1D27 top highlight
                    else if (side < -0.28f && off.magnitude > rUsed * 0.22f)
                        farArmCols[x, y] = ColJacketDark;     // #42080E bottom shadow
                    else
                        farArmCols[x, y] = ColJacketBase;     // #6B121A base
                }
            }

            // Preserve bright red V-neck collar completely untouched (x <= 36 at y=35..38 stays torso/collar)
            for (int y = 35; y <= 38; y++)
            {
                farArmMask[35, y] = false;
                farArmMask[36, y] = false;
            }

            // Crisp 1px #141215 dark outline around exposed sleeve edges
            int[] sdx = { -1, 1, 0, 0 };
            int[] sdy = { 0, 0, -1, 1 };
            for (int y = 26; y <= 39; y++)
            {
                for (int x = 36; x <= 46; x++)
                {
                    if (farArmMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 36 && nx <= 46 && ny >= 27 && ny <= 39 && farArmMask[nx, ny])
                        {
                            if (!(x <= 36 && y >= 37))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 27; y <= 39; y++)
                for (int x = 36; x <= 46; x++)
                    if (farArmMask[x, y]) c.Set(x, y, farArmCols[x, y]);

            // 1-2px Bright Red Wrist Taping (#FF2A2A) at X=45, Y=29 (and 28)
            c.Set(45, 29, ColRedBright);
            c.Set(45, 28, ColRedBright);
            c.Set(44, 28, ColRedShadow);
            c.Set(45, 30, ColSeamOutline);

            // Tense 3px Probing Open Hand ahead of wrist toward waist/belly height (tip at X=48, Y=27)
            var handMask = new bool[FrameSize, FrameSize];
            var handCols = new Color32[FrameSize, FrameSize];
            handMask[46, 29] = true; handCols[46, 29] = ColSkinHi;     // Top knuckle / index finger
            handMask[46, 28] = true; handCols[46, 28] = ColSkinBase;   // #D9A78B palm
            handMask[46, 27] = true; handCols[46, 27] = ColSkinShadow; // #A87960 underside shadow
            handMask[47, 28] = true; handCols[47, 28] = ColSkinBase;   // #D9A78B extended fingers
            handMask[47, 27] = true; handCols[47, 27] = ColSkinShadow; // #A87960 lower edge
            handMask[48, 27] = true; handCols[48, 27] = ColSkinBase;   // #D9A78B 1px sharp fingertip at (48, 27)!

            for (int y = 26; y <= 30; y++)
            {
                for (int x = 45; x <= 49; x++)
                {
                    if (handMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 45 && nx <= 49 && ny >= 26 && ny <= 30 && handMask[nx, ny])
                        {
                            if (!(x == 45 && (y == 28 || y == 29)))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 26; y <= 30; y++)
                for (int x = 45; x <= 49; x++)
                    if (handMask[x, y]) c.Set(x, y, handCols[x, y]);

            // -----------------------------------------------------------------
            // LAYER 4: Forward-Jutting Neck & Unmasked Head (Crown Y=51..52px)
            // Exact v2 facial features (2px brow, 1px sclera+pupil, nose+shadow, 2px mouth, chin shadow, sideburn)
            // shifted forward-down (+3px X, -1px Y) so face glares menacingly at CROW!
            // -----------------------------------------------------------------
            const int hdx = 3;
            const int hdy = -2; // Neck/head shifted +3 forward, -2 down -> crown outline hits Y=51..52!

            var headMask = new bool[FrameSize, FrameSize];
            var headCols = new Color32[FrameSize, FrameSize];

            // Forward-angled neck leaning from upper collar (y=39) up-forward to chin (y=41)
            for (int x = 30 + hdx; x <= 32 + hdx; x++)
            {
                headMask[x - 1, 39] = true; headCols[x - 1, 39] = ColSkinShadow;
                headMask[x, 40] = true; headCols[x, 40] = ColSkinDeep; // #8C5842 chin-neck separation
            }

            // Face profile (y = 43..50 + hdy -> 41..48)
            for (int y = 43; y <= 50; y++)
            {
                int xMin = (y == 43) ? 30 : 28;
                int xMax = 35;
                if (y == 43) xMax = 34;
                else if (y == 44) xMax = 35;
                else if (y == 45) xMax = 35;
                else if (y == 46) xMax = 35;
                else if (y == 47) xMax = 36; // 1px forward protruding nose tip
                else if (y == 48) xMax = 35;
                else if (y >= 49) xMax = 34;

                for (int x = xMin; x <= xMax; x++)
                {
                    int gx = x + hdx;
                    int gy = y + hdy;
                    headMask[gx, gy] = true;
                    if (y == 43)
                        headCols[gx, gy] = ColSkinDeep;
                    else if (y == 44 && x >= 34)
                        headCols[gx, gy] = ColSkinShadow;
                    else if (y == 46 && x == 35)
                        headCols[gx, gy] = ColSkinDeep;
                    else if ((y == 47 && x == 36) || (y == 47 && x == 33))
                        headCols[gx, gy] = ColSkinHi;
                    else
                        headCols[gx, gy] = ColSkinBase;
                }
            }

            // Closed Mouth (2px #6E3E2E)
            headCols[34 + hdx, 45 + hdy] = ColMouth;
            headCols[35 + hdx, 45 + hdy] = ColMouth;

            // Eyebrow (2px #1E1A1D) & Sharp Eye (1px #F2F2F2 + 1px #121014)
            headCols[33 + hdx, 49 + hdy] = ColHairBase;
            headCols[34 + hdx, 49 + hdy] = ColHairBase;
            headCols[33 + hdx, 48 + hdy] = ColEyeWhite;
            headCols[34 + hdx, 48 + hdy] = ColEyePupil;

            // Ear
            headCols[30 + hdx, 46 + hdy] = ColSkinShadow;
            headCols[30 + hdx, 47 + hdy] = ColSkinBase;

            // Messy Dark-Brown Hair & Extended Sideburns/Nape (y = 43..52 + hdy -> 41..50, crown outline Y=51)
            for (int y = 43; y <= 52; y++)
            {
                int hMin = 27;
                int hMax = 29;
                if (y == 52) { hMin = 29; hMax = 33; }
                else if (y == 51) { hMin = 28; hMax = 34; }
                else if (y == 50) { hMin = 27; hMax = 35; }
                else if (y == 49) { hMin = 27; hMax = 31; }
                else if (y == 48) { hMin = 27; hMax = 30; }
                else if (y == 47) { hMin = 27; hMax = 29; }
                else if (y == 46) { hMin = 27; hMax = 29; }
                else if (y <= 45) { hMin = 27; hMax = 28; }

                for (int x = hMin; x <= hMax; x++)
                {
                    int gx = x + hdx;
                    int gy = y + hdy;
                    headMask[gx, gy] = true;
                    bool hi = (y == 51 && x >= 30 && x <= 32) ||
                              (y == 50 && (x == 29 || x == 33)) ||
                              (y == 48 && x == 29) ||
                              (y == 46 && x == 28);
                    headCols[gx, gy] = hi ? ColHairHi : ColHairBase;
                }
            }
            headMask[32 + hdx, 49 + hdy] = true; headCols[32 + hdx, 49 + hdy] = ColHairBase;
            headMask[35 + hdx, 50 + hdy] = true; headCols[35 + hdx, 50 + hdy] = ColHairHi;
            headMask[26 + hdx, 47 + hdy] = true; headCols[26 + hdx, 47 + hdy] = ColHairBase;
            headMask[26 + hdx, 49 + hdy] = true; headCols[26 + hdx, 49 + hdy] = ColHairHi;
            headMask[26 + hdx, 44 + hdy] = true; headCols[26 + hdx, 44 + hdy] = ColHairBase;

            CommitWithOutline(c, headMask, headCols);

            // -----------------------------------------------------------------
            // LAYER 5 (FOREGROUND RIGHT ARM + RED WRIST TAPE + LOW HIP GRIP + 12PX SASHIMI KNIFE)
            // Elbow pulled back behind ribs -> hand tight at right hip (X=27, Y=24)
            // Razor-sharp 12px blade aims down-forward cleanly toward (X=39, Y=18)
            // -----------------------------------------------------------------
            var nearArmMask = new bool[FrameSize, FrameSize];
            var nearArmCols = new Color32[FrameSize, FrameSize];
            // Hunched shoulder (28.5, 36.5) -> Elbow pulled back (23.5, 29.0) -> Forearm forward to hip (26.0, 25.0)
            PaintCapsule(nearArmMask, nearArmCols, new Vector2(28.5f, 36.5f), new Vector2(23.5f, 29.0f), 1.45f,
                ColJacketBase, ColJacketDark, new Vector2(-0.5f, 0.2f));
            PaintCapsule(nearArmMask, nearArmCols, new Vector2(23.5f, 29.0f), new Vector2(25.8f, 25.2f), 1.3f,
                ColJacketBase, ColJacketHi, new Vector2(0.2f, 0.9f));
            CommitWithOutline(c, nearArmMask, nearArmCols);

            // Vivid Red Wrist Taping (#FF2A2A / #B81820) right before low hip grip
            c.Set(25, 25, ColRedBright);
            c.Set(25, 24, ColRedShadow);
            c.Set(26, 25, ColRedBright);
            c.Set(26, 24, ColRedBright);
            c.Set(25, 26, ColOutline); c.Set(26, 26, ColOutline);
            c.Set(25, 23, ColOutline); c.Set(26, 23, ColOutline);

            // Bare Right Hand at right hip/pelvis (X=27, Y=24)
            DrawCompactBareHand(c, new Vector2(27f, 24f));

            // Razor Sashimi Knife: Handle (25..27,24..25) -> Guard (28,23..24) -> 12px Tapered Blade to (39,18)
            DrawLowCombatKnife(c);

            return c;
        }

        private static void DrawCompactBareHand(PixelCanvas c, Vector2 pos)
        {
            int gx = Mathf.RoundToInt(pos.x);
            int gy = Mathf.RoundToInt(pos.y);

            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 2; dx++)
                {
                    if ((dx == -1 || dx == 2) && (dy == -1 || dy == 1)) continue;
                    bool edge = dx == -1 || dx == 2 || dy == -1 || dy == 1;
                    if (edge)
                    {
                        if (!c.Has(gx + dx, gy + dy))
                            c.Set(gx + dx, gy + dy, ColOutline);
                    }
                    else
                    {
                        c.Set(gx + dx, gy + dy, dx == 1 ? ColSkinHi : ColSkinBase);
                    }
                }
            }
        }

        private static void DrawLowCombatKnife(PixelCanvas c)
        {
            // 1) Handle (Tsuka): 3px dark brown-black (#1A1618) tucked at (25,25)->(27,24)
            c.Set(25, 25, ColGrip);
            c.Set(26, 25, ColGrip);
            c.Set(27, 24, ColGrip);
            // Bare knuckles gripping handle cleanly at (27, 24)
            c.Set(27, 24, ColSkinBase);
            c.Set(27, 25, ColSkinHi);

            // 2) Crossguard: 2px dark steel (#3D4652) right ahead of bare fist
            c.Set(28, 23, ColGuard);
            c.Set(28, 24, ColGuard);

            // 3) 12px Razor Sashimi Blade from (28,23) -> tip (39,18)
            // 1..7px section (x = 28..34): exact 2px thick (#5C6878 top spine + #FFFFFF pure white lower edge)
            int[] baseY = { 23, 23, 22, 22, 21, 21, 20 };
            for (int i = 0; i < baseY.Length; i++)
            {
                int bx = 28 + i;
                int by = baseY[i];
                // Skip overwriting guard at bx=28 top pixel; paint full blade from x=29 onward (guard occupies 28)
                if (bx == 28) continue;
                c.Set(bx, by + 1, ColBladeMune);
                c.Set(bx, by, ColBladeWhite);
            }
            // Also anchor 7th thick pixel at x=35 cleanly before tapering 8..12 (x=36..39)
            c.Set(35, 21, ColBladeMune);
            c.Set(35, 20, ColBladeWhite);

            // 8..12px taper section (x = 36..39, smoothly narrowing to isolated 1px tip at (39, 18)!)
            c.Set(36, 20, ColBladeSilver); // #DCE6F0 (1px)
            c.Set(37, 19, ColBladeSilver); // #DCE6F0 (1px)
            c.Set(38, 19, ColBladeWhite);  // #FFFFFF (1px)
            c.Set(39, 18, ColBladeWhite);  // #FFFFFF (isolated 1px razor point at X=39, Y=18!)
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
