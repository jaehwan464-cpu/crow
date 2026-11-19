using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeRunGenerator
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

        private const string SheetAssetPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Run.png";
        private const string PreviewAssetPath = "Assets/Sprites/Enemies/Knife/preview_knife_run_v3.png";

        // Palette 100% locked to enemy_knife_clean_64.png / Enemy_Knife_Idle / Enemy_Knife_Walk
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

        private struct RunPose
        {
            public int BodyDy;           // 0 flight apex (crown Y=52), -1 contact (Y=51), -2 passing dip (Y=50)
            public float LeanSlope;      // ~0.27 -> 15 deg natural forward sprint lean

            // Left (far/empty-hand) arm: ~90 deg bent elbow, swinging opposite to right knife arm
            public Vector2 LeftElbow;
            public Vector2 LeftWrist;

            // Right (near/knife) arm: ~90 deg bent elbow, swinging opposite to legs;
            // knife aims ~35 deg down-forward when back behind waist, ~15 deg down-forward when forward at chest
            public Vector2 RightElbow;
            public Vector2 RightWrist;
            public float KnifeAngleDeg;

            // Left (far) leg
            public Vector2 LeftHip;
            public Vector2 LeftKnee;
            public Vector2 LeftAnkle;
            public int LeftBootMinX;
            public int LeftBootMaxX;
            public int LeftBootY;
            public bool LeftToeDown;

            // Right (near) leg
            public Vector2 RightHip;
            public Vector2 RightKnee;
            public Vector2 RightAnkle;
            public int RightBootMinX;
            public int RightBootMaxX;
            public int RightBootY;
            public bool RightToeDown;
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

        [MenuItem("Tools/CROW/Generate Enemy_Knife_Run (C# Texture2D)")]
        public static void GenerateFromMenu()
        {
            Debug.Log(Generate());
        }

        public static string Generate()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            RunPose[] poses = BuildSprintCyclePoses();
            var frames = new FrameCanvas[FrameCount];

            var metrics = new List<string>();
            for (int f = 0; f < FrameCount; f++)
            {
                frames[f] = RenderRunFrame(poses[f]);
                metrics.Add($"F{f + 1}:Y=[{frames[f].MinY()}..{frames[f].MaxY()}],GroundX={frames[f].GetFeetSpanAtGround()}");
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
            return $"Generated Enemy_Knife_Run & preview_knife_run_v3 | {string.Join(" | ", metrics)} | " +
                   $"PPU={(importer != null ? importer.spritePixelsPerUnit : 0)}, Sprites={sprites.Length}, SceneDirty={dirty}";
        }

        private static RunPose[] BuildSprintCyclePoses()
        {
            // 15-deg forward sprint cycle (12 FPS loop), unmodified original head block tucked tightly to collar (<=1px neck),
            // both 90-deg bent arms swinging opposite to legs, 12px knife rotating naturally (-35 deg back .. -15 deg forward):
            return new[]
            {
                // F1 - Right Contact (Crown Y=51, Right boot flat Y=0 slightly bent knee, Left back Y=2, LeftArm forward, RightArm back)
                new RunPose
                {
                    BodyDy = -1,
                    LeanSlope = 0.27f, // ~15.1 deg
                    LeftElbow = new Vector2(36.8f, 32.0f),
                    LeftWrist = new Vector2(41.2f, 35.0f),
                    RightElbow = new Vector2(25.2f, 32.5f),
                    RightWrist = new Vector2(27.0f, 27.2f),
                    KnifeAngleDeg = -35f, // From behind waist, aiming ~35 deg forward-down
                    LeftHip = new Vector2(28.0f, 24.0f),
                    LeftKnee = new Vector2(22.8f, 14.8f),
                    LeftAnkle = new Vector2(18.0f, 6.2f),
                    LeftBootMinX = 15, LeftBootMaxX = 20, LeftBootY = 2, LeftToeDown = true,
                    RightHip = new Vector2(30.8f, 24.0f),
                    RightKnee = new Vector2(36.8f, 14.0f),
                    RightAnkle = new Vector2(38.2f, 4.0f),
                    RightBootMinX = 37, RightBootMaxX = 43, RightBootY = 0, RightToeDown = false,
                },
                // F2 - Right Passing / Down (Lowest Crown Y=50, Right bent Y=0, Left passing Y=3, Arms crossing at ribs)
                new RunPose
                {
                    BodyDy = -2,
                    LeanSlope = 0.27f,
                    LeftElbow = new Vector2(31.8f, 31.2f),
                    LeftWrist = new Vector2(33.5f, 29.8f),
                    RightElbow = new Vector2(28.5f, 30.8f),
                    RightWrist = new Vector2(32.5f, 27.5f),
                    KnifeAngleDeg = -26f, // Swinging past waist toward front
                    LeftHip = new Vector2(27.8f, 23.0f),
                    LeftKnee = new Vector2(29.2f, 14.8f),
                    LeftAnkle = new Vector2(24.8f, 7.2f),
                    LeftBootMinX = 22, LeftBootMaxX = 27, LeftBootY = 3, LeftToeDown = false,
                    RightHip = new Vector2(30.2f, 23.0f),
                    RightKnee = new Vector2(34.8f, 12.8f),
                    RightAnkle = new Vector2(31.2f, 4.0f),
                    RightBootMinX = 30, RightBootMaxX = 36, RightBootY = 0, RightToeDown = false,
                },
                // F3 - Right Push-off / Airborne (Highest Crown Y=52, Right toe Y=2, Left knee Y=4, RightArm chest forward, LeftArm back)
                new RunPose
                {
                    BodyDy = 0,
                    LeanSlope = 0.27f,
                    LeftElbow = new Vector2(26.5f, 34.0f),
                    LeftWrist = new Vector2(21.5f, 32.0f),
                    RightElbow = new Vector2(33.2f, 32.2f),
                    RightWrist = new Vector2(38.0f, 32.2f),
                    KnifeAngleDeg = -15f, // Forward chest level aiming ~15 deg down-forward
                    LeftHip = new Vector2(30.8f, 25.0f),
                    LeftKnee = new Vector2(38.2f, 17.5f),
                    LeftAnkle = new Vector2(35.8f, 8.2f),
                    LeftBootMinX = 34, LeftBootMaxX = 39, LeftBootY = 4, LeftToeDown = false,
                    RightHip = new Vector2(28.4f, 25.0f),
                    RightKnee = new Vector2(23.5f, 14.8f),
                    RightAnkle = new Vector2(18.5f, 6.2f),
                    RightBootMinX = 15, RightBootMaxX = 20, RightBootY = 2, RightToeDown = true,
                },
                // F4 - Left Contact (Opposite of F1, Crown Y=51, Left flat Y=0, Right back Y=2, RightArm returning from forward, LeftArm starting forward)
                new RunPose
                {
                    BodyDy = -1,
                    LeanSlope = 0.27f,
                    LeftElbow = new Vector2(27.5f, 32.2f),
                    LeftWrist = new Vector2(24.2f, 29.0f),
                    RightElbow = new Vector2(32.5f, 31.8f),
                    RightWrist = new Vector2(37.2f, 31.2f),
                    KnifeAngleDeg = -18f, // Returning from forward apex
                    LeftHip = new Vector2(30.8f, 24.0f),
                    LeftKnee = new Vector2(36.8f, 14.0f),
                    LeftAnkle = new Vector2(38.2f, 4.0f),
                    LeftBootMinX = 37, LeftBootMaxX = 43, LeftBootY = 0, LeftToeDown = false,
                    RightHip = new Vector2(28.0f, 24.0f),
                    RightKnee = new Vector2(22.8f, 14.8f),
                    RightAnkle = new Vector2(18.0f, 6.2f),
                    RightBootMinX = 15, RightBootMaxX = 20, RightBootY = 2, RightToeDown = true,
                },
                // F5 - Left Passing / Down (Lowest Crown Y=50, Left bent Y=0, Right passing outside Y=3, Arms crossing at side)
                new RunPose
                {
                    BodyDy = -2,
                    LeanSlope = 0.27f,
                    LeftElbow = new Vector2(34.5f, 31.2f),
                    LeftWrist = new Vector2(39.0f, 32.8f),
                    RightElbow = new Vector2(28.2f, 30.8f),
                    RightWrist = new Vector2(31.5f, 27.2f),
                    KnifeAngleDeg = -27f, // Crossing back past waist
                    LeftHip = new Vector2(28.8f, 23.0f),
                    LeftKnee = new Vector2(34.8f, 12.8f),
                    LeftAnkle = new Vector2(31.2f, 4.0f),
                    LeftBootMinX = 30, LeftBootMaxX = 36, LeftBootY = 0, LeftToeDown = false,
                    RightHip = new Vector2(29.8f, 23.0f),
                    RightKnee = new Vector2(31.8f, 14.8f),
                    RightAnkle = new Vector2(26.2f, 7.2f),
                    RightBootMinX = 24, RightBootMaxX = 29, RightBootY = 3, RightToeDown = false,
                },
                // F6 - Left Push-off / Airborne (Highest Crown Y=52, Left toe Y=2, Right knee Y=4, LeftArm forward chest, RightArm back behind waist -> F1)
                new RunPose
                {
                    BodyDy = 0,
                    LeanSlope = 0.27f,
                    LeftElbow = new Vector2(36.8f, 33.0f),
                    LeftWrist = new Vector2(41.2f, 36.0f),
                    RightElbow = new Vector2(25.8f, 33.2f),
                    RightWrist = new Vector2(27.5f, 27.8f),
                    KnifeAngleDeg = -34f, // Pulled back behind waist bridging smoothly into F1
                    LeftHip = new Vector2(28.4f, 25.0f),
                    LeftKnee = new Vector2(23.5f, 14.8f),
                    LeftAnkle = new Vector2(18.5f, 6.2f),
                    LeftBootMinX = 15, LeftBootMaxX = 20, LeftBootY = 2, LeftToeDown = true,
                    RightHip = new Vector2(30.8f, 25.0f),
                    RightKnee = new Vector2(38.2f, 17.5f),
                    RightAnkle = new Vector2(35.8f, 8.2f),
                    RightBootMinX = 34, RightBootMaxX = 39, RightBootY = 4, RightToeDown = false,
                }
            };
        }

        private static FrameCanvas RenderRunFrame(RunPose p)
        {
            var c = new FrameCanvas();
            int dy = p.BodyDy;

            // Torso leans forward ~15 deg from hip y=25+dy up to collar y=41+dy (16px span -> +4px forward)
            float shoulderLeanDx = 14.0f * p.LeanSlope;
            Vector2 farShoulder = new Vector2(29.0f + shoulderLeanDx, 39.2f + dy);
            Vector2 nearShoulder = new Vector2(32.8f + shoulderLeanDx, 38.8f + dy);

            // -----------------------------------------------------------------
            // LAYER 0: FAR ARM (LEFT EMPTY ARM - OUT OF POCKET, BENT ~90 DEG)
            // Drawn behind torso/legs when swinging backward
            // -----------------------------------------------------------------
            RenderSwingingEmptyArm(c, farShoulder, p.LeftElbow, p.LeftWrist);

            // -----------------------------------------------------------------
            // LAYER 1A: FAR LEG (LEFT LEG - DARKER SHADOW #101217 / #191C24 + #121014 OUTLINE)
            // -----------------------------------------------------------------
            Color32 farMain = ColPantsDark;
            Color32 farHi = p.LeftBootMinX >= 34 ? ColPantsBase : ColPantsDark;
            DrawArticulatedLeg(c, p.LeftHip, p.LeftKnee, p.LeftAnkle,
                p.LeftBootMinX, p.LeftBootMaxX, p.LeftBootY, p.LeftToeDown,
                farMain, farHi, isNearLeg: false);

            // -----------------------------------------------------------------
            // LAYER 1B: NEAR LEG (RIGHT LEG - BRIGHTER #292E3B HIGHLIGHT + #121014 OUTLINE)
            // -----------------------------------------------------------------
            DrawArticulatedLeg(c, p.RightHip, p.RightKnee, p.RightAnkle,
                p.RightBootMinX, p.RightBootMaxX, p.RightBootY, p.RightToeDown,
                ColPantsBase, ColPantsHi, isNearLeg: true);

            // Subtle pelvic crease shadow under belt
            c.Set(28, 23 + dy, ColPantsDark);
            c.Set(29, 24 + dy, ColPantsDark);

            // -----------------------------------------------------------------
            // LAYER 2: 15-DEG FORWARD-LEANING CROPPED BLOUSON TORSO (Y=25+dy .. 42+dy)
            // -----------------------------------------------------------------
            RenderLeaningTorso15(c, dy, p.LeanSlope);

            // -----------------------------------------------------------------
            // LAYER 3: EXACT UNMODIFIED ORIGINAL HEAD PIXEL BLOCK FROM enemy_knife_clean_64
            // Tucked directly onto collar (<=1px neck exposed) and shifted +2px ahead of chest.
            // -----------------------------------------------------------------
            RenderOriginalHeadBlock(c, dy, p.LeanSlope);

            // Re-stamp forearm portion of LeftArm when it pumps out ahead of the chest (X >= 37)
            if (p.LeftWrist.x >= 37.0f)
            {
                RenderSwingingEmptyArmForearmOnly(c, p.LeftElbow, p.LeftWrist);
            }

            // -----------------------------------------------------------------
            // LAYER 4: NEAR KNIFE ARM (RIGHT ARM) & 12px SASHIMI KNIFE (Dynamic Counter-Swing)
            // Drawn in foreground over hip/waist edge so arm & blade stay sharp and clear.
            // -----------------------------------------------------------------
            RenderNearKnifeArmAndBlade(c, nearShoulder, p.RightElbow, p.RightWrist, p.KnifeAngleDeg);

            return c;
        }

        private static void DrawArticulatedLeg(FrameCanvas c, Vector2 hip, Vector2 knee, Vector2 ankle,
            int bootMinX, int bootMaxX, int bootY, bool toeDown,
            Color32 baseCol, Color32 hiCol, bool isNearLeg)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            Vector2 hiDir = new Vector2(0.95f, 0.20f);
            float hiThreshold = isNearLeg ? 0.0f : 0.35f;
            PaintTaperedSegment(mask, cols, hip, knee, 2.15f, 1.88f, baseCol, hiCol, hiDir, hiThreshold);
            PaintTaperedSegment(mask, cols, knee, ankle, 1.86f, 1.62f, baseCol, hiCol, hiDir, hiThreshold);
            DrawRunBoot(mask, cols, bootMinX, bootMaxX, bootY, toeDown, isNearLeg);

            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };
            int maxLegY = Mathf.RoundToInt(hip.y) + 2;

            for (int y = GroundY; y <= maxLegY; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (mask[x, y]) continue;
                    if (y < bootY) continue;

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

        private static void DrawRunBoot(bool[,] mask, Color32[,] cols, int xMin, int xMax, int bootY,
            bool toeDown, bool isNearLeg)
        {
            int baseY = bootY > 0 ? bootY + 1 : 0;
            for (int localY = 0; localY <= 3; localY++)
            {
                int y = baseY + localY;
                if (y < GroundY || y >= FrameSize) continue;

                int left = xMin;
                int right = localY <= 1 ? xMax : (localY == 2 ? xMax - 1 : xMin + 2);

                if (toeDown)
                {
                    if (localY == 0) { left = xMin + 2; right = xMax; }
                    else if (localY == 1) { left = xMin + 1; right = xMax; }
                    else if (localY == 2) { left = xMin; right = xMax - 1; }
                    else { left = xMin; right = xMin + 2; }
                }

                for (int x = left; x <= right; x++)
                {
                    if (x <= 0 || x >= FrameSize - 1) continue;
                    mask[x, y] = true;
                    if (isNearLeg && localY == 2 && x >= left + 1 && x <= right - 1)
                        cols[x, y] = ColBootHi;
                    else
                        cols[x, y] = ColBootBase;
                }
            }
        }

        private static void PaintTaperedSegment(bool[,] mask, Color32[,] colors, Vector2 top, Vector2 bot,
            float rTop, float rBot, Color32 baseCol, Color32 hiCol, Vector2 highlightDir, float hiThreshold)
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
                        colors[x, y] = (side > hiThreshold && offset.magnitude > radius * 0.14f) ? hiCol : baseCol;
                    }
                }
            }
        }

        private static void RenderLeaningTorso15(FrameCanvas c, int dy, float leanSlope)
        {
            var torsoMask = new bool[FrameSize, FrameSize];
            var torsoCols = new Color32[FrameSize, FrameSize];

            // Cropped blouson torso leaning ~15 deg forward from hip y=25+dy up to shoulder y=41+dy (+ collar y=42+dy)
            for (int row = 0; row <= 16; row++)
            {
                int sy = 27 + row;
                int destY = 25 + row + dy;
                int leanDx = Mathf.RoundToInt(row * leanSlope);

                int baseLeftX = sy <= 29 ? 27 : (sy <= 34 ? 26 : (sy <= 40 ? 25 : (sy == 41 ? 26 : 27)));
                int baseRightX = sy <= 28 ? 34 : (sy <= 33 ? 34 : (sy <= 39 ? 35 : (sy <= 41 ? 34 : 32)));
                if (sy == 43) { baseLeftX = 27; baseRightX = 31; }

                int leftX = baseLeftX + leanDx;
                int rightX = baseRightX + leanDx;

                for (int x = leftX; x <= rightX; x++)
                {
                    if (x <= 0 || x >= FrameSize - 1 || destY < GroundY || destY >= FrameSize - 1) continue;
                    torsoMask[x, destY] = true;

                    if (row == 0)
                    {
                        int buckleCenter = 30 + leanDx;
                        torsoCols[x, destY] = (x == buckleCenter || x == buckleCenter + 1) ? ColSilverBuckle : ColBootBase;
                        continue;
                    }

                    int localX = x - leanDx;
                    bool inInnerTee = (sy >= 34 && sy <= 42 && (localX == 31 || localX == 32 || (sy >= 37 && sy <= 40 && localX == 33))) ||
                                      (sy >= 28 && sy <= 33 && (localX == 32 || (sy >= 31 && localX == 31)));
                    if (inInnerTee)
                        torsoCols[x, destY] = (sy >= 36 && localX == 32) ? ColInnerTeeHi : ColInnerTee;
                    else if (x == leftX || (sy >= 31 && localX == 30) || (sy <= 30 && localX == 31) || row == 1)
                        torsoCols[x, destY] = ColJacketDark;
                    else if (x == rightX || (sy >= 38 && x <= leftX + 3) || (sy >= 36 && x >= rightX - 1))
                        torsoCols[x, destY] = ColJacketHi;
                    else
                        torsoCols[x, destY] = ColJacketBase;
                }
            }

            // Popped blouson collar at y=42+dy (with 1px neck tucked right above)
            int collarDx = Mathf.RoundToInt(17f * leanSlope); // +5px
            int collarY = 42 + dy;
            SetMasked(torsoMask, torsoCols, 27 + collarDx, collarY, ColJacketDark);
            SetMasked(torsoMask, torsoCols, 28 + collarDx, collarY, ColJacketHi);
            SetMasked(torsoMask, torsoCols, 29 + collarDx, collarY, ColJacketBase);
            SetMasked(torsoMask, torsoCols, 28 + collarDx, collarY + 1, ColJacketHi);
            SetMasked(torsoMask, torsoCols, 34 + Mathf.RoundToInt(15f * leanSlope), 40 + dy, ColJacketHi);

            CommitWithOutline(c, torsoMask, torsoCols);
        }

        private static void SetMasked(bool[,] mask, Color32[,] cols, int x, int y, Color32 col)
        {
            if (x <= 0 || x >= FrameSize - 1 || y < GroundY || y >= FrameSize - 1) return;
            mask[x, y] = true;
            cols[x, y] = col;
        }

        private static void RenderOriginalHeadBlock(FrameCanvas c, int dy, float leanSlope)
        {
            // EXACT unmodified 10-row head+hair pixel block copied 1:1 from enemy_knife_clean_64.png (EnemyKnifeBaseGenerator.cs)
            // plus max 1px neck bridge sitting directly inside the popped blouson collar (no extra hair tails, no giraffe neck):
            string[] exactOriginalHead =
            {
                "....OOOOO....", // row 0 -> Y = 52 + dy (Apex=52, Contact=51, Down=50)
                "...OHLLLHO...", // row 1
                "..OHHHLHHHO..", // row 2
                ".OHHHHHHHHO..", // row 3
                "OHHHHHHSOOO..", // row 4
                ".OHHHHDSSWOO.", // row 5 (exact 1px #E6E6E6 eye + #141215 pupil)
                "OHHHHHSSSSSO.", // row 6
                ".OHHODSSSSO..", // row 7
                "..OHODSSSDO..", // row 8
                "....OODDDDO..", // row 9 (chin bottom at Y=43+dy -> <=1px neck above collar Y=42+dy!)
                ".....ODDSO...", // row 10 (1px tucked neck meeting popped collar at Y=42+dy)
            };

            // Torso leans forward +4px at collar (center ~33); place head +2px forward of chest (headStartX=29 -> center ~36.5)
            int headStartX = 29;
            int headTopY = 52 + dy;

            for (int row = 0; row < exactOriginalHead.Length; row++)
            {
                int gy = headTopY - row;
                string line = exactOriginalHead[row];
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
        }

        private static void RenderSwingingEmptyArm(FrameCanvas c, Vector2 shoulder, Vector2 elbow, Vector2 wrist)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            Vector2 hiDir = new Vector2(0.45f, 0.85f).normalized;
            PaintArmSegment(mask, cols, shoulder, elbow, 1.25f, 1.05f, hiDir, farArm: true);
            PaintArmSegment(mask, cols, elbow, wrist, 1.05f, 0.90f, hiDir, farArm: true);

            CommitSleeveWithOutline(c, mask, cols, shoulder);
            DrawRedWristAndFist(c, wrist, elbow, isFarArm: true);
        }

        private static void RenderSwingingEmptyArmForearmOnly(FrameCanvas c, Vector2 elbow, Vector2 wrist)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            Vector2 hiDir = new Vector2(0.45f, 0.85f).normalized;
            PaintArmSegment(mask, cols, elbow, wrist, 1.05f, 0.90f, hiDir, farArm: true);

            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };
            for (int y = 20; y <= 46; y++)
            {
                for (int x = 36; x < FrameSize - 1; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 37 && nx < FrameSize && ny >= 0 && ny < FrameSize && mask[nx, ny])
                        {
                            c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 20; y <= 46; y++)
                for (int x = 37; x < FrameSize - 1; x++)
                    if (mask[x, y]) c.Set(x, y, cols[x, y]);

            DrawRedWristAndFist(c, wrist, elbow, isFarArm: true);
        }

        private static void RenderNearKnifeArmAndBlade(FrameCanvas c, Vector2 shoulder, Vector2 elbow, Vector2 wrist, float knifeAngleDeg)
        {
            var mask = new bool[FrameSize, FrameSize];
            var cols = new Color32[FrameSize, FrameSize];

            Vector2 hiDir = new Vector2(0.85f, 0.45f).normalized;
            PaintArmSegment(mask, cols, shoulder, elbow, 1.30f, 1.10f, hiDir, farArm: false);
            PaintArmSegment(mask, cols, elbow, wrist, 1.10f, 0.95f, hiDir, farArm: false);

            CommitSleeveWithOutline(c, mask, cols, shoulder);
            DrawRedWristAndFist(c, wrist, elbow, isFarArm: false);
            DrawSwingingForwardKnife(c, wrist, knifeAngleDeg);
        }

        private static void PaintArmSegment(bool[,] mask, Color32[,] cols, Vector2 a, Vector2 b,
            float rA, float rB, Vector2 hiDir, bool farArm)
        {
            Vector2 ab = b - a;
            float lenSq = Mathf.Max(0.0001f, Vector2.Dot(ab, ab));
            int minX = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(a.x, b.x) - 3));
            int maxX = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(a.x, b.x) + 3));
            int minY = Mathf.Max(1, Mathf.FloorToInt(Mathf.Min(a.y, b.y) - 3));
            int maxY = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(Mathf.Max(a.y, b.y) + 3));

            Color32 mainCol = farArm ? ColJacketDark : ColJacketBase;
            Color32 hiCol = farArm ? ColJacketBase : ColJacketHi;
            Color32 darkCol = ColJacketDark;

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 ap = new Vector2(x, y) - a;
                    float t = Mathf.Clamp01(Vector2.Dot(ap, ab) / lenSq);
                    Vector2 closest = a + ab * t;
                    float r = Mathf.Lerp(rA, rB, t);
                    Vector2 off = new Vector2(x, y) - closest;
                    float dist = off.magnitude;
                    if (dist > r) continue;

                    mask[x, y] = true;
                    float side = off.sqrMagnitude > 0.001f ? Vector2.Dot(off.normalized, hiDir) : 0f;
                    if (side > 0.20f && dist > r * 0.14f)
                        cols[x, y] = hiCol;
                    else if (!farArm && side < -0.28f && dist > r * 0.18f)
                        cols[x, y] = darkCol;
                    else
                        cols[x, y] = mainCol;
                }
            }
        }

        private static void CommitSleeveWithOutline(FrameCanvas c, bool[,] mask, Color32[,] cols, Vector2 shoulder)
        {
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };
            for (int y = 18; y <= 46; y++)
            {
                for (int x = 14; x <= 48; x++)
                {
                    if (mask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < FrameSize && ny >= 0 && ny < FrameSize && mask[nx, ny])
                        {
                            if (Vector2.Distance(new Vector2(x, y), shoulder) > 1.75f)
                                c.Set(x, y, ColSeamOutline);
                            break;
                        }
                    }
                }
            }
            for (int y = 18; y <= 46; y++)
                for (int x = 14; x <= 48; x++)
                    if (mask[x, y]) c.Set(x, y, cols[x, y]);
        }

        private static void DrawRedWristAndFist(FrameCanvas c, Vector2 wrist, Vector2 elbow, bool isFarArm)
        {
            Vector2 foreDir = (wrist - elbow).sqrMagnitude > 0.01f ? (wrist - elbow).normalized : Vector2.right;
            Vector2 perp = new Vector2(-foreDir.y, foreDir.x);

            // 2px Bright Red Wrist Taping (#FF2A2A)
            int wx = Mathf.RoundToInt(wrist.x);
            int wy = Mathf.RoundToInt(wrist.y);
            Vector2 tA = wrist - perp * 0.45f;
            Vector2 tB = wrist + perp * 0.55f;
            c.Set(Mathf.RoundToInt(tA.x), Mathf.RoundToInt(tA.y), ColWristTape);
            c.Set(Mathf.RoundToInt(tB.x), Mathf.RoundToInt(tB.y), ColWristTape);

            Vector2 fistCenter = wrist + foreDir * 1.45f;
            int x0 = Mathf.RoundToInt(fistCenter.x);
            int y0 = Mathf.RoundToInt(fistCenter.y);

            var fMask = new bool[FrameSize, FrameSize];
            var fCols = new Color32[FrameSize, FrameSize];
            SetFistPx(fMask, fCols, x0, y0, isFarArm ? ColSkinShadow : ColSkinBase);
            SetFistPx(fMask, fCols, x0 + 1, y0, isFarArm ? ColSkinBase : ColSkinHi);
            SetFistPx(fMask, fCols, x0, y0 - 1, ColSkinShadow);
            SetFistPx(fMask, fCols, x0 + 1, y0 - 1, isFarArm ? ColSkinShadow : ColSkinBase);

            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };
            for (int y = y0 - 2; y <= y0 + 1; y++)
            {
                for (int x = x0 - 1; x <= x0 + 2; x++)
                {
                    if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize || fMask[x, y]) continue;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + dx4[k];
                        int ny = y + dy4[k];
                        if (nx >= 0 && nx < FrameSize && ny >= 0 && ny < FrameSize && fMask[nx, ny])
                        {
                            if (!(x == Mathf.RoundToInt(tA.x) && y == Mathf.RoundToInt(tA.y)) &&
                                !(x == Mathf.RoundToInt(tB.x) && y == Mathf.RoundToInt(tB.y)) &&
                                !(x == wx && y == wy))
                            {
                                c.Set(x, y, ColSeamOutline);
                            }
                            break;
                        }
                    }
                }
            }
            for (int y = y0 - 2; y <= y0 + 1; y++)
                for (int x = x0 - 1; x <= x0 + 2; x++)
                    if (x >= 0 && x < FrameSize && y >= 0 && y < FrameSize && fMask[x, y])
                        c.Set(x, y, fCols[x, y]);
        }

        private static void SetFistPx(bool[,] fMask, Color32[,] fCols, int x, int y, Color32 col)
        {
            if (x < 0 || x >= FrameSize || y < 0 || y >= FrameSize) return;
            fMask[x, y] = true;
            fCols[x, y] = col;
        }

        private static void DrawSwingingForwardKnife(FrameCanvas c, Vector2 wrist, float angleDeg)
        {
            // Oriented 12px Sashimi Knife anchored at right fist, pointing down-forward (~35 deg when arm back .. ~15 deg when arm forward)
            float rad = angleDeg * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Cos(rad), Mathf.Sin(rad)).normalized;

            int handX = Mathf.RoundToInt(wrist.x) + 1;
            int handY = Mathf.RoundToInt(wrist.y);

            // Pommel behind fist & 2px steel crossguard ahead of knuckles
            Vector2 pommelPt = new Vector2(handX, handY) - dir * 1.3f;
            c.Set(Mathf.RoundToInt(pommelPt.x), Mathf.RoundToInt(pommelPt.y), ColGrip);

            Vector2 guardPt = new Vector2(handX, handY) + dir * 2.0f;
            int gx = Mathf.RoundToInt(guardPt.x);
            int gy = Mathf.RoundToInt(guardPt.y);
            c.Set(gx, gy, ColGuard);
            c.Set(gx, gy + 1, ColGuard);

            // 10px tapered blade ending in an isolated 1px razor-sharp white point
            const int bladeSteps = 10;
            Vector2 bladeOrigin = guardPt + dir * 1.0f;
            for (int step = 0; step < bladeSteps; step++)
            {
                Vector2 pt = bladeOrigin + dir * step;
                int bx = Mathf.RoundToInt(pt.x);
                int by = Mathf.RoundToInt(pt.y);

                if (step >= bladeSteps - 2)
                {
                    c.Set(bx, by, ColBladeWhite);
                }
                else if (step == bladeSteps - 3)
                {
                    c.Set(bx, by + 1, ColBladeSilver);
                    c.Set(bx, by, ColBladeWhite);
                }
                else
                {
                    Color32 spineCol = step >= bladeSteps - 5 ? ColBladeSilver : ColBladeMune;
                    c.Set(bx, by + 1, spineCol);
                    c.Set(bx, by, ColBladeWhite);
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
                    // Pivot tick ONLY in sub-floor band; ZERO vertical lines over characters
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
                string spriteName = $"Enemy_Knife_Run_{i}";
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
