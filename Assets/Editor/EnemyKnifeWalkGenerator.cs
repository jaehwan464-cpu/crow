using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeWalkGenerator
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount;      // 384
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int PreviewWidth = SheetWidth * PreviewScale;   // 1536
        private const int PreviewHeight = SheetHeight * PreviewScale; // 256
        private const float SheetPPU = 64f;
        private static readonly Vector2 SheetPivot = new Vector2(0.5f, 0f);
        private const int GroundY = 0;

        private const string SheetAssetPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Walk.png";
        private const string PreviewAssetPath = "Assets/Sprites/Enemies/Knife/preview_knife_walk_v1.png";

        // Palette 100% locked to enemy_knife_clean_64.png (new_v2)
        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);        // #121014
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255);    // #141215

        private static readonly Color32 ColHairBase = new Color32(31, 27, 32, 255);       // #1F1B20
        private static readonly Color32 ColHairHi = new Color32(56, 49, 59, 255);         // #38313B

        private static readonly Color32 ColSkinBase = new Color32(212, 161, 132, 255);    // #D4A184
        private static readonly Color32 ColSkinShadow = new Color32(150, 104, 80, 255);   // #966850
        private static readonly Color32 ColSkinHi = new Color32(228, 182, 155, 255);
        private static readonly Color32 ColEyeWhite = new Color32(230, 230, 230, 255);    // #E6E6E6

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

        private struct WalkPose
        {
            public int BodyDy;           // 0 standing/passing/reach, -1 contact dip
            public int PocketDx;         // -1, 0, +1 subtle hip follow
            public int HairTailFlutter;  // 0 neutral, +1 contact bounce tail lift
            public int ArmSwingDx;       // -2, 0, +2, +3, 0, -1
            public int BladeForwardDx;   // horizontal run over 10px drop -> 51 deg .. 68 deg

            // Left (far) leg: hip -> knee -> ankle, plus boot grounding/lift
            public Vector2 LeftKnee;
            public Vector2 LeftAnkle;
            public int LeftBootMinX;
            public int LeftBootMaxX;
            public int LeftBootY;
            public bool LeftHeelLift;

            // Right (near) leg: hip -> knee -> ankle, plus boot grounding/lift
            public Vector2 RightKnee;
            public Vector2 RightAnkle;
            public int RightBootMinX;
            public int RightBootMaxX;
            public int RightBootY;
            public bool RightHeelLift;
        }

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

        [MenuItem("Tools/CROW/Generate Enemy_Knife_Walk (C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            WalkPose[] poses = BuildWalkCyclePoses();
            var frames = new FrameCanvas[FrameCount];

            var metrics = new List<string>();
            for (int f = 0; f < FrameCount; f++)
            {
                frames[f] = RenderWalkFrame(poses[f]);
                metrics.Add($"F{f + 1}:Y=[{frames[f].MinY()}..{frames[f].MaxY()}],Feet={frames[f].GetFeetSpanAtGround()}");
            }

            var sheetTex = new Texture2D(SheetWidth, SheetHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            sheetTex.SetPixels32(new Color32[SheetWidth * SheetHeight]);

            for (int f = 0; f < FrameCount; f++)
                for (int y = 0; y < FrameSize; y++)
                    for (int x = 0; x < FrameSize; x++)
                    {
                        Color32 c = frames[f].Get(x, y);
                        if (c.a > 0) sheetTex.SetPixel(f * FrameSize + x, y, c);
                    }
            sheetTex.Apply();

            string absSheetPath = Path.Combine(projectRoot, SheetAssetPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absSheetPath) ?? string.Empty);
            File.WriteAllBytes(absSheetPath, sheetTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheetTex);

            const int standingCrownY = 54;
            BuildPreviewSheet(frames, standingCrownY, Path.Combine(projectRoot, PreviewAssetPath));

            AssetDatabase.Refresh();
            var sprites = ConfigureAndSliceSheet(SheetAssetPath);
            ConfigurePreviewTexture(PreviewAssetPath);
            AssetDatabase.SaveAssets();

            var importer = AssetImporter.GetAtPath(SheetAssetPath) as TextureImporter;
            bool dirty = SceneManager.GetActiveScene().isDirty;
            return $"Generated Enemy_Knife_Walk & preview_knife_walk_v1 | {string.Join(" | ", metrics)} | " +
                   $"PPU={(importer != null ? importer.spritePixelsPerUnit : 0)}, Sprites={sprites.Length}, SceneDirty={dirty}";
        }

        private static WalkPose[] BuildWalkCyclePoses()
        {
            return new[]
            {
                // F1: Right Contact (Right boot flat Y=0 ahead, Left trailing heel lifted, Body Y-1, Knife Arm X-2)
                new WalkPose
                {
                    BodyDy = -1,
                    PocketDx = -1,
                    HairTailFlutter = 1,
                    ArmSwingDx = -2,
                    BladeForwardDx = 4, // atan2(10, 4) ~= 68 deg steep down-forward
                    LeftKnee = new Vector2(26.0f, 15.0f),
                    LeftAnkle = new Vector2(23.5f, 4.8f),
                    LeftBootMinX = 21, LeftBootMaxX = 26, LeftBootY = 0, LeftHeelLift = true,
                    RightKnee = new Vector2(35.0f, 14.5f),
                    RightAnkle = new Vector2(37.2f, 4.0f),
                    RightBootMinX = 36, RightBootMaxX = 41, RightBootY = 0, RightHeelLift = false,
                },
                // F2: Right Passing (Right leg straight support Y=0, Left leg bent Y=2 passing BEHIND Right leg, Body Y+0, Arm X+0)
                new WalkPose
                {
                    BodyDy = 0,
                    PocketDx = 0,
                    HairTailFlutter = 0,
                    ArmSwingDx = 0,
                    BladeForwardDx = 6, // atan2(10, 6) ~= 59 deg
                    LeftKnee = new Vector2(29.8f, 16.0f),
                    LeftAnkle = new Vector2(26.2f, 6.2f),
                    LeftBootMinX = 23, LeftBootMaxX = 28, LeftBootY = 2, LeftHeelLift = false,
                    RightKnee = new Vector2(31.5f, 15.5f),
                    RightAnkle = new Vector2(31.5f, 4.0f),
                    RightBootMinX = 30, RightBootMaxX = 35, RightBootY = 0, RightHeelLift = false,
                },
                // F3: Left Reach / High Point (Right pushing off Y=0 behind, Left reaching forward toe Y=1, Body Y+0, Arm X+2)
                new WalkPose
                {
                    BodyDy = 0,
                    PocketDx = 1,
                    HairTailFlutter = 0,
                    ArmSwingDx = 2,
                    BladeForwardDx = 7, // atan2(10, 7) ~= 55 deg
                    LeftKnee = new Vector2(34.8f, 15.0f),
                    LeftAnkle = new Vector2(37.2f, 5.2f),
                    LeftBootMinX = 36, LeftBootMaxX = 41, LeftBootY = 1, LeftHeelLift = false,
                    RightKnee = new Vector2(27.5f, 15.0f),
                    RightAnkle = new Vector2(25.0f, 4.8f),
                    RightBootMinX = 23, RightBootMaxX = 28, RightBootY = 0, RightHeelLift = true,
                },
                // F4: Left Contact (Opposite of F1: Left flat Y=0 ahead, Right trailing heel lifted, Body Y-1, Arm X+3 apex)
                new WalkPose
                {
                    BodyDy = -1,
                    PocketDx = 1,
                    HairTailFlutter = 1,
                    ArmSwingDx = 3,
                    BladeForwardDx = 8, // atan2(10, 8) ~= 51 deg forward apex
                    LeftKnee = new Vector2(35.0f, 14.5f),
                    LeftAnkle = new Vector2(37.2f, 4.0f),
                    LeftBootMinX = 36, LeftBootMaxX = 41, LeftBootY = 0, LeftHeelLift = false,
                    RightKnee = new Vector2(26.2f, 15.0f),
                    RightAnkle = new Vector2(23.5f, 4.8f),
                    RightBootMinX = 21, RightBootMaxX = 26, RightBootY = 0, RightHeelLift = true,
                },
                // F5: Left Passing (Left straight support Y=0, Right bent Y=2 passing OUTSIDE Left leg, Body Y+0, Arm X+0)
                new WalkPose
                {
                    BodyDy = 0,
                    PocketDx = 0,
                    HairTailFlutter = 0,
                    ArmSwingDx = 0,
                    BladeForwardDx = 6, // atan2(10, 6) ~= 59 deg
                    LeftKnee = new Vector2(31.2f, 15.5f),
                    LeftAnkle = new Vector2(31.2f, 4.0f),
                    LeftBootMinX = 30, LeftBootMaxX = 35, LeftBootY = 0, LeftHeelLift = false,
                    RightKnee = new Vector2(33.8f, 16.2f),
                    RightAnkle = new Vector2(27.8f, 6.2f),
                    RightBootMinX = 25, RightBootMaxX = 30, RightBootY = 2, RightHeelLift = false,
                },
                // F6: Right Reach / High Point (Left pushing off Y=0 behind, Right reaching forward Y=1 toward F1, Body Y+0, Arm X-1)
                new WalkPose
                {
                    BodyDy = 0,
                    PocketDx = -1,
                    HairTailFlutter = 0,
                    ArmSwingDx = -1,
                    BladeForwardDx = 5, // atan2(10, 5) ~= 63 deg bridging cleanly into F1
                    LeftKnee = new Vector2(27.5f, 15.0f),
                    LeftAnkle = new Vector2(25.0f, 4.8f),
                    LeftBootMinX = 23, LeftBootMaxX = 28, LeftBootY = 0, LeftHeelLift = true,
                    RightKnee = new Vector2(34.8f, 15.0f),
                    RightAnkle = new Vector2(37.2f, 5.2f),
                    RightBootMinX = 36, RightBootMaxX = 41, RightBootY = 1, RightHeelLift = false,
                }
            };
        }

        private static FrameCanvas RenderWalkFrame(WalkPose p)
        {
            var c = new FrameCanvas();
            int dy = p.BodyDy;
            int hipY = 27 + dy;

            // -----------------------------------------------------------------
            // LAYER 1A: FAR LEG (LEFT LEG) - Darker shadow tone (#101217, #191C24)
            // Always drawn first so crossing leg separation stays razor crisp.
            // -----------------------------------------------------------------
            Vector2 leftHip = new Vector2(29.2f, hipY);
            Color32 leftMain = ColPantsDark;
            Color32 leftHi = p.LeftBootMinX >= 34 ? ColPantsBase : ColPantsDark; // Slightly lifted mid-dark only when stepping ahead
            DrawArticulatedLeg(c, leftHip, p.LeftKnee, p.LeftAnkle, p.LeftBootMinX, p.LeftBootMaxX, p.LeftBootY, p.LeftHeelLift,
                leftMain, leftHi, isNearLeg: false);

            // -----------------------------------------------------------------
            // LAYER 1B: NEAR LEG (RIGHT LEG) - Brighter highlight tone (#191C24, #292E3B)
            // Drawn over far leg with its own #121014 perimeter outline for crisp separation.
            // -----------------------------------------------------------------
            Vector2 rightHip = new Vector2(31.8f, hipY);
            DrawArticulatedLeg(c, rightHip, p.RightKnee, p.RightAnkle, p.RightBootMinX, p.RightBootMaxX, p.RightBootY, p.RightHeelLift,
                ColPantsBase, ColPantsHi, isNearLeg: true);

            // Subtle inner-hip crease shadow under belt when hips separate
            c.Set(30, 24 + dy, ColPantsDark);
            c.Set(31, 25 + dy, ColPantsDark);

            // -----------------------------------------------------------------
            // LAYER 2: CROPPED BLOUSON TORSO (Y = 27+dy .. 45+dy)
            // -----------------------------------------------------------------
            RenderTorso(c, dy);

            // -----------------------------------------------------------------
            // LAYER 3: HEAD (Height 9px: Y = 45+dy .. 54+dy) + 1px Nape Hair Flutter
            // -----------------------------------------------------------------
            RenderHeadAndWolfcut(c, dy, p.HairTailFlutter);

            // -----------------------------------------------------------------
            // LAYER 4: BACK ARM (LEFT ARM - FIXED IN SIDE POCKET, +-1px hip motion)
            // -----------------------------------------------------------------
            RenderPocketArm(c, dy, p.PocketDx);

            // -----------------------------------------------------------------
            // LAYER 5: FRONT KNIFE ARM & 12px SASHIMI KNIFE (Natural Counter-Swing)
            // -----------------------------------------------------------------
            RenderFrontKnifeArmAndBlade(c, dy, p.ArmSwingDx, p.BladeForwardDx);

            return c;
        }

        private static void DrawArticulatedLeg(FrameCanvas c, Vector2 hip, Vector2 knee, Vector2 ankle,
            int bootMinX, int bootMaxX, int bootY, bool heelLift,
            Color32 baseCol, Color32 hiCol, bool isNearLeg)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            Vector2 hiDir = new Vector2(0.95f, 0.15f);
            PaintTaperedSegment(mask, cols, hip, knee, 2.08f, 1.88f, baseCol, hiCol, hiDir);
            PaintTaperedSegment(mask, cols, knee, ankle, 1.86f, 1.66f, baseCol, hiCol, hiDir);
            DrawWalkBoot(mask, cols, bootMinX, bootMaxX, bootY, heelLift, isNearLeg);

            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };
            int maxLegY = Mathf.RoundToInt(hip.y);

            for (int y = GroundY; y <= maxLegY; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (mask[x, y]) continue;
                    // Do not fill GroundY outline under lifted boots or lifted trailing heels
                    if (y < bootY) continue;
                    if (heelLift && y == GroundY && x < bootMinX + 3) continue;

                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < FrameSize && ny >= GroundY && ny <= maxLegY && mask[nx, ny])
                        {
                            c.Set(x, y, ColOutline);
                            break;
                        }
                    }
                }
            }

            for (int y = GroundY; y <= maxLegY; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (mask[x, y]) c.Set(x, y, cols[x, y]);

            // Subtle thigh/knee crease highlight on near leg so crossing frames stay unmistakably distinct
            if (isNearLeg)
            {
                int kx = Mathf.RoundToInt(knee.x) + 1;
                int ky = Mathf.RoundToInt(knee.y);
                if (kx >= 0 && kx < FrameSize && ky >= 2 && ky <= maxLegY && mask[kx, ky])
                    c.Set(kx, ky, hiCol);
                if (kx - 1 >= 0 && ky - 1 >= 2 && mask[kx - 1, ky - 1])
                    c.Set(kx - 1, ky - 1, ColPantsDark);
            }
        }

        private static void DrawWalkBoot(bool[,] mask, Color32[,] cols, int xMin, int xMax, int bootY, bool heelLift, bool highlightToe)
        {
            // Grounded boot (bootY==0) sits on 0..3; lifted boot (bootY>=1) has mask 1px above so bottom outline matches exact bootY
            int baseY = bootY > 0 ? bootY + 1 : 0;
            for (int localY = 0; localY <= 3; localY++)
            {
                int y = baseY + localY;
                if (y < GroundY || y >= FrameSize) continue;

                int left = xMin;
                int right = localY <= 1 ? xMax : (localY == 2 ? xMax - 1 : xMin + 2);

                // Trailing foot push-off: ball/toe stays planted on GroundY, heel lifts up 1px
                if (heelLift && localY == 0)
                    left = xMin + 3;

                for (int x = left; x <= right; x++)
                {
                    if (x <= 0 || x >= FrameSize - 1) continue;
                    mask[x, y] = true;
                    if (highlightToe && localY == 2 && x >= left + 1 && x <= right - 1)
                        cols[x, y] = ColBootHi;
                    else
                        cols[x, y] = ColBootBase;
                }
            }
        }

        private static void PaintTaperedSegment(bool[,] mask, Color32[,] colors, Vector2 top, Vector2 bot,
            float rTop, float rBot, Color32 baseCol, Color32 hiCol, Vector2 highlightDir)
        {
            Vector2 ab = bot - top;
            float abLenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            Vector2 hDir = highlightDir.normalized;

            float maxR = Mathf.Max(rTop, rBot);
            int minX = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(top.x, bot.x) - maxR - 2));
            int maxX = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(top.x, bot.x) + maxR + 2));
            int minY = Mathf.Max(GroundY, Mathf.FloorToInt(Mathf.Min(top.y, bot.y) - maxR - 2));
            int maxY = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(top.y, bot.y) + maxR + 2));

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
                        colors[x, y] = (side > 0.25f && offset.magnitude > radius * 0.20f) ? hiCol : baseCol;
                    }
                }
            }
        }

        private static void RenderTorso(FrameCanvas c, int dy)
        {
            var torsoMask = new bool[FrameSize, FrameSize];
            var torsoCols = new Color32[FrameSize, FrameSize];

            for (int sy = 27; sy <= 43; sy++)
            {
                int y = sy + dy;
                int leftX = sy <= 29 ? 28 : (sy <= 34 ? 27 : (sy <= 40 ? 26 : (sy == 41 ? 27 : 28)));
                int rightX = sy <= 28 ? 35 : (sy <= 33 ? 35 : (sy <= 39 ? 36 : (sy <= 41 ? 35 : 33)));
                if (sy == 43) { leftX = 28; rightX = 32; }

                for (int x = leftX; x <= rightX; x++)
                {
                    torsoMask[x, y] = true;

                    if (sy == 27)
                    {
                        torsoCols[x, y] = (x == 31 || x == 32) ? ColSilverBuckle : ColBootBase;
                        continue;
                    }

                    bool inInnerTee = (sy >= 34 && sy <= 42 && (x == 32 || x == 33 || (sy >= 37 && sy <= 40 && x == 34))) ||
                                      (sy >= 28 && sy <= 33 && (x == 33 || (sy >= 31 && x == 32)));
                    if (inInnerTee)
                        torsoCols[x, y] = (sy >= 36 && x == 33) ? ColInnerTeeHi : ColInnerTee;
                    else if (x == leftX || (sy >= 31 && x == 31) || (sy <= 30 && x == 32) || sy == 28)
                        torsoCols[x, y] = ColJacketDark;
                    else if (x == rightX || (sy >= 38 && x <= leftX + 3) || (sy >= 36 && x >= rightX - 1))
                        torsoCols[x, y] = ColJacketHi;
                    else
                        torsoCols[x, y] = ColJacketBase;
                }
            }

            torsoMask[27, 44 + dy] = true; torsoCols[27, 44 + dy] = ColJacketDark;
            torsoMask[28, 44 + dy] = true; torsoCols[28, 44 + dy] = ColJacketHi;
            torsoMask[29, 44 + dy] = true; torsoCols[29, 44 + dy] = ColJacketBase;
            torsoMask[28, 45 + dy] = true; torsoCols[28, 45 + dy] = ColJacketHi;
            torsoMask[34, 42 + dy] = true; torsoCols[34, 42 + dy] = ColJacketHi;

            CommitWithOutline(c, torsoMask, torsoCols);
        }

        private static void RenderHeadAndWolfcut(FrameCanvas c, int dy, int hairTailFlutter)
        {
            string[] headGrid =
            {
                "....OOOOO....", // y=54
                "...OHLLLHO...", // y=53
                "..OHHHLHHHO..", // y=52
                ".OHHHHHHHHO..", // y=51
                "OHHHHHHSOOO..", // y=50
                ".OHHHHDSSWOO.", // y=49
                "OHHHHHSSSSSO.", // y=48
                ".OHHODSSSSO..", // y=47
                "..OHODSSSDO..", // y=46
                "....OODDDDO..", // y=45
                ".....ODDSO...", // y=44
                ".....ODSSO...", // y=43
            };

            const int headStartX = 25;
            int headTopY = 54 + dy;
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

            // Subtle 1px back wolfcut tail bounce on impact dip frames without changing crown height
            if (hairTailFlutter != 0)
            {
                c.Set(24, 49 + dy, ColSeamOutline);
                c.Set(25, 49 + dy, ColHairBase);
                c.Set(25, 48 + dy, ColSeamOutline);
            }
        }

        private static void RenderPocketArm(FrameCanvas c, int dy, int pocketDx)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            float elbowShift = pocketDx * 0.65f;
            float wristShift = pocketDx * 0.85f;

            Vector2 rSh = new Vector2(26.2f, 40.2f + dy);
            Vector2 rEl = new Vector2(23.2f + elbowShift, 33.0f + dy);
            Vector2 rWr = new Vector2(26.6f + wristShift, 26.8f + dy);
            Vector2 rearHiDir = new Vector2(-0.85f, 0.45f).normalized;

            Vector2 ruDir = rEl - rSh;
            float ruLenSq = Mathf.Max(0.0001f, Vector2.Dot(ruDir, ruDir));
            Vector2 rfDir = rWr - rEl;
            float rfLenSq = Mathf.Max(0.0001f, Vector2.Dot(rfDir, rfDir));

            int yMin = 26 + dy;
            int yMax = 41 + dy;
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = 20; x <= 29; x++)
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

                    mask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, rearHiDir) : 0f;
                    if (side > 0.22f && off.magnitude > rUsed * 0.15f)
                        cols[x, y] = ColJacketHi;
                    else if (side < -0.25f && off.magnitude > rUsed * 0.18f)
                        cols[x, y] = ColJacketDark;
                    else
                        cols[x, y] = ColJacketBase;
                }
            }

            // Preserve clean breathing gap between back waist (X=27..28) and pocket elbow inner edge
            int gapLeft = Mathf.Min(26, 26 + pocketDx);
            for (int sy = 30; sy <= 35; sy++)
            {
                int y = sy + dy;
                mask[gapLeft, y] = false;
                mask[27, y] = false;
            }

            int[] sdx = { -1, 1, 0, 0 };
            int[] sdy = { 0, 0, -1, 1 };
            for (int y = yMin - 1; y <= yMax + 1; y++)
            {
                for (int x = 19; x <= 30; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 20 && nx <= 29 && ny >= yMin && ny <= yMax && mask[nx, ny])
                        {
                            if (!(y >= 38 + dy && x >= 27))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = yMin; y <= yMax; y++)
                for (int x = 20; x <= 29; x++)
                    if (mask[x, y]) c.Set(x, y, cols[x, y]);

            // Pocket slit & 2px red wrist taping tucked cleanly into pocket mouth
            int wx = 26 + pocketDx;
            int wy = 26 + dy;
            c.Set(wx, wy, ColWristTape);
            c.Set(wx + 1, wy, ColWristTape);
            c.Set(wx + 1, wy - 1, ColSeamOutline);
            c.Set(wx + 2, wy - 1, ColSeamOutline);
            c.Set(wx, wy - 1, ColPantsDark);
        }

        private static void RenderFrontKnifeArmAndBlade(FrameCanvas c, int dy, int armSwingDx, int bladeForwardDx)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            // Center-aligned vertical hang is wristX ~ 35.5; ArmSwingDx (-2 .. +3) produces crisp natural swing
            float wristCenterX = 35.5f + armSwingDx;
            float elbowCenterX = armSwingDx < 0 ? 35.4f + armSwingDx * 0.45f : 35.4f + armSwingDx * 0.55f;
            int swingLiftY = armSwingDx >= 2 ? 1 : 0; // Gentle pendulum arc rise at forward swing peak

            Vector2 fSh = new Vector2(35.0f, 40.3f + dy);
            Vector2 fEl = new Vector2(elbowCenterX, 33.2f + dy + (armSwingDx > 0 ? 0.4f : 0f));
            Vector2 fWr = new Vector2(wristCenterX, 26.8f + dy + swingLiftY);
            Vector2 sideHiDir = new Vector2(0.90f, 0.35f).normalized;

            Vector2 uDir = fEl - fSh;
            float uLenSq = Mathf.Max(0.0001f, Vector2.Dot(uDir, uDir));
            Vector2 fDir = fWr - fEl;
            float fLenSq = Mathf.Max(0.0001f, Vector2.Dot(fDir, fDir));

            int yMin = 25 + dy;
            int yMax = 41 + dy;
            for (int y = yMin; y <= yMax; y++)
            {
                for (int x = 31; x <= 42; x++)
                {
                    Vector2 p = new Vector2(x, y);
                    float tu = Mathf.Clamp01(Vector2.Dot(p - fSh, uDir) / uLenSq);
                    Vector2 cu = fSh + uDir * tu;
                    float du = Vector2.Distance(p, cu);
                    float ru = Mathf.Lerp(1.30f, 1.12f, tu);

                    float tf = Mathf.Clamp01(Vector2.Dot(p - fEl, fDir) / fLenSq);
                    Vector2 cf = fEl + fDir * tf;
                    float df = Vector2.Distance(p, cf);
                    float rf = Mathf.Lerp(1.12f, 0.96f, tf);

                    if (du > ru && df > rf) continue;

                    mask[x, y] = true;
                    Vector2 off = (du / ru <= df / rf) ? (p - cu) : (p - cf);
                    float rUsed = (du / ru <= df / rf) ? ru : rf;

                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, sideHiDir) : 0f;
                    if (side > 0.22f && off.magnitude > rUsed * 0.15f)
                        cols[x, y] = ColJacketHi;
                    else if (side < -0.25f && off.magnitude > rUsed * 0.18f)
                        cols[x, y] = ColJacketDark;
                    else
                        cols[x, y] = ColJacketBase;
                }
            }

            // Preserve front open tee collar clean above Y=37
            for (int sy = 37; sy <= 41; sy++)
                for (int x = 31; x <= 33; x++)
                    mask[x, sy + dy] = false;

            int[] sdx = { -1, 1, 0, 0 };
            int[] sdy = { 0, 0, -1, 1 };
            for (int y = yMin - 1; y <= yMax + 1; y++)
            {
                for (int x = 30; x <= 43; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 31 && nx <= 42 && ny >= yMin && ny <= yMax && mask[nx, ny])
                        {
                            if (!(x <= 35 && y >= 38 + dy))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = yMin; y <= yMax; y++)
                for (int x = 31; x <= 42; x++)
                    if (mask[x, y]) c.Set(x, y, cols[x, y]);

            // Red Wrist Taping (2px #FF2A2A) + Closed Fist Hand + 12px Sashimi Knife
            int wx = Mathf.RoundToInt(wristCenterX);
            int wy = 26 + dy + swingLiftY;

            c.Set(wx - 1, wy, ColSeamOutline);
            c.Set(wx, wy, ColWristTape);
            c.Set(wx + 1, wy, ColWristTape);
            c.Set(wx + 2, wy, ColSeamOutline);

            var hMask = new bool[FrameSize, FrameSize];
            var hCols = new Color32[FrameSize, FrameSize];
            hMask[wx, wy - 1] = true;     hCols[wx, wy - 1] = ColSkinBase;
            hMask[wx + 1, wy - 1] = true; hCols[wx + 1, wy - 1] = ColSkinHi;
            hMask[wx, wy - 2] = true;     hCols[wx, wy - 2] = ColSkinShadow;
            hMask[wx + 1, wy - 2] = true; hCols[wx + 1, wy - 2] = ColSkinBase;

            for (int y = wy - 3; y <= wy; y++)
            {
                for (int x = wx - 1; x <= wx + 2; x++)
                {
                    if (hMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + sdx[k];
                        int ny = y + sdy[k];
                        if (nx >= 0 && nx < FrameSize && ny >= 0 && ny < FrameSize && hMask[nx, ny])
                        {
                            if (!(y == wy && (x == wx || x == wx + 1)))
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = wy - 3; y <= wy; y++)
                for (int x = wx - 1; x <= wx + 2; x++)
                    if (hMask[x, y]) c.Set(x, y, hCols[x, y]);

            DrawAngledForwardKnife(c, wx, wy, bladeForwardDx);
        }

        private static void DrawAngledForwardKnife(FrameCanvas c, int handLeftX, int wristY, int bladeForwardDx)
        {
            // Pommel behind grip + 2px steel crossguard under fist
            c.Set(handLeftX - 1, wristY - 1, ColGrip);
            int guardY = wristY - 3;
            c.Set(handLeftX + 1, guardY, ColGuard);
            c.Set(handLeftX + 2, guardY, ColGuard);

            // 10-row stepped blade (total length 12px including guard/tip) pointing down-forward (51..68 deg)
            const int dropRows = 10;
            int startX = handLeftX + 2;
            for (int step = 0; step < dropRows; step++)
            {
                int by = (guardY - 1) - step;
                float t = (step + 1) / (float)dropRows;
                int edgeX = startX + Mathf.RoundToInt(t * bladeForwardDx);

                if (step == dropRows - 1)
                {
                    // Isolated 1px razor-sharp point
                    c.Set(edgeX, by, ColBladeWhite);
                }
                else if (step == dropRows - 2)
                {
                    c.Set(edgeX, by, ColBladeWhite);
                }
                else if (step == dropRows - 3)
                {
                    c.Set(edgeX, by, ColBladeSilver);
                }
                else
                {
                    Color32 spineCol = step >= dropRows - 5 ? ColBladeSilver : ColBladeMune;
                    c.Set(edgeX - 1, by, spineCol);
                    c.Set(edgeX, by, ColBladeWhite);
                }
            }
        }

        private static void CommitWithOutline(FrameCanvas c, bool[,] mask, Color32[,] colors)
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
                        if (nx >= 0 && nx < FrameSize && ny >= GroundY && ny < FrameSize && mask[nx, ny])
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

        // =====================================================================
        // 4x Nearest-Neighbor Inspection Sheet (1536x256, 1 row x 6 frames)
        // =====================================================================
        private static void BuildPreviewSheet(FrameCanvas[] frames, int standingCrownY, string absPreviewPath)
        {
            var tex = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(28, 32, 42, 255);
            Color32 bgB = new Color32(36, 41, 53, 255);
            Color32 floorSub = new Color32(18, 22, 30, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crownLine = new Color32(255, 110, 110, 190);
            Color32 divCol = new Color32(95, 110, 140, 255);
            Color32 tickCol = new Color32(235, 245, 255, 255);

            int cellW = FrameSize * PreviewScale; // 256
            const int previewFloorRow = 1;
            int groundYPreview = previewFloorRow * PreviewScale; // 4
            int crownPreview = (standingCrownY + previewFloorRow) * PreviewScale + (PreviewScale - 1);

            for (int y = 0; y < PreviewHeight; y++)
            {
                for (int x = 0; x < PreviewWidth; x++)
                {
                    Color32 col = y < groundYPreview
                        ? floorSub
                        : (((x / 16) + (y / 16)) % 2 == 0) ? bgA : bgB;

                    if (y == groundYPreview || y == groundYPreview - 1)
                        col = groundLine;

                    if (y == crownPreview && (x / 8) % 2 == 0)
                        col = crownLine;

                    int localX = x % cellW;
                    // Pivot tick ONLY in sub-floor band; ZERO vertical lines over characters!
                    if (y < groundYPreview && (localX == 32 * PreviewScale || localX == 32 * PreviewScale + 1))
                        col = tickCol;

                    if (x > 0 && localX == 0)
                        col = divCol;

                    tex.SetPixel(x, y, col);
                }
            }

            for (int f = 0; f < FrameCount; f++)
            {
                int offsetX = f * cellW;
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    int destSy = sy + previewFloorRow;
                    if (destSy >= FrameSize) continue;
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 src = frames[f].Get(sx, sy);
                        if (src.a == 0) continue;
                        int bx = offsetX + sx * PreviewScale;
                        int by = destSy * PreviewScale;
                        for (int oy = 0; oy < PreviewScale; oy++)
                            for (int ox = 0; ox < PreviewScale; ox++)
                                tex.SetPixel(bx + ox, by + oy, src);
                    }
                }

                DrawFrameTag(tex, offsetX + 8, PreviewHeight - 4, f + 1, new Color32(255, 130, 130, 255));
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
                new[] { "101", "101", "111", "001", "001" }, // 4
                new[] { "111", "100", "111", "001", "111" }, // 5
                new[] { "111", "100", "111", "101", "111" }  // 6
            };
            DrawGlyph(tex, startX, startY, fGlyph, 2, col);
            DrawGlyph(tex, startX + 9, startY, digits[Mathf.Clamp(index - 1, 0, digits.Length - 1)], 2, col);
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
                string spriteName = $"Enemy_Knife_Walk_{i}";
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
    }
}
