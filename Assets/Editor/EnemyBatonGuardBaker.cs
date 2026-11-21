using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 4-frame Stab-Proof Vest Break (Chest Impact + Sparks -> Armor Shatter Recoil -> Balance Recovery -> Damaged-Vest Ready)
    /// baker for Enemy_Baton matching DummyBatonEnemy's 1st-hit armor break behavior.
    /// Strictly loads the 12 finalized vertical (0-deg) 64x64 part PNGs from disk,
    /// outputs Enemy_Baton_Guard.png (256x64) and preview_baton_guard_v1.png (1024x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyBatonGuardBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 4;
        private const int SheetWidth = FrameSize * FrameCount;      // 256
        private const int SheetHeight = FrameSize;                  // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Baton/Parts";
        private const string GuardSheetRelPath = "Assets/Sprites/Enemies/Baton/Sheets/Enemy_Baton_Guard.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Baton/preview_baton_guard_v1.png";

        // Exact part-local pivots matching finalized EnemyBatonPartsGenerator v4 parts
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 37.0f);
        private static readonly Vector2 TorsoLocalRightShoulderBase = new Vector2(26.5f, 34.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(36.5f, 35.0f);
        private static readonly Vector2 TorsoLocalLeftShoulderMid = new Vector2(35.5f, 35.0f);
        private static readonly Vector2 TorsoLocalLeftShoulderBack = new Vector2(27.5f, 34.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.0f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 35.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.0f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 35.0f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 BatonLocalGrip = new Vector2(31.5f, 39.5f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.25f, 37.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        // Locked Slum Baton palette colors for clean chest crack & shattered vest debris
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);        // #141215
        private static readonly Color32 ColUndershirt = new Color32(0x1E, 0x21, 0x26, 0xFF);     // #1E2126 exposed inner fabric
        private static readonly Color32 ColArmorDark = new Color32(0x24, 0x29, 0x23, 0xFF);      // #242923
        private static readonly Color32 ColArmorBase = new Color32(0x3A, 0x42, 0x39, 0xFF);      // #3A4239
        private static readonly Color32 ColArmorHi = new Color32(0x50, 0x5A, 0x4E, 0xFF);        // #505A4E
        private static readonly Color32 ColBuckleSilver = new Color32(0x94, 0xA3, 0xB8, 0xFF);   // #94A3B8
        private static readonly Color32 ColSparkCore = new Color32(0xFF, 0xF4, 0xD2, 0xFF);      // Warm white impact flash
        private static readonly Color32 ColSparkAmber = new Color32(0xFF, 0xA6, 0x33, 0xFF);     // Matches guard break spark

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct GuardFramePose
        {
            public string Label;
            public int FrameIndex;               // 0..3 for progressive armor shatter & debris
            public float PelvisOffsetX;
            public float BodyDy;
            public float TorsoPitchDeg;          // (-) recoil backward (-X), (+) forward lean (+X)
            public float RightShoulderAdvanceX;

            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;

            public float RightUpperDeg;
            public float RightLowerDeg;
            public float BatonDeg;

            public float LeftUpperDeg;
            public float LeftLowerDeg;
        }

        private static readonly string[] PartFileNames =
        {
            "01_Head.png",
            "02_Torso.png",
            "03_Pelvis.png",
            "04_Arm_R_Upper.png",
            "05_Arm_R_Lower.png",
            "06_Arm_L_Upper.png",
            "07_Arm_L_Lower.png",
            "08_Baton.png",
            "09_Leg_Front_Thigh.png",
            "10_Leg_Front_Calf.png",
            "11_Leg_Back_Thigh.png",
            "12_Leg_Back_Calf.png"
        };

        [MenuItem("Crow/Sprites/Bake Enemy Baton Guard Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            GuardFramePose[] poses = BuildArmorBreakPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleArmorBreakFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"{poses[f].Label}:{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(GuardSheetRelPath));
            AssetDatabase.ImportAsset(GuardSheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureGuardSheetImporter(GuardSheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyBatonGuardBaker] Baked 4-frame Vest Break -> {GuardSheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static GuardFramePose[] BuildArmorBreakPoses()
        {
            return new[]
            {
                // F1: Chest Impact & Vest Crack Burst - Absorbs slash on chest vest, torso jolts -6 deg, sparks + plate fragments burst outward
                new GuardFramePose
                {
                    Label = "F1",
                    FrameIndex = 0,
                    PelvisOffsetX = -1.0f,
                    BodyDy = -0.5f,
                    TorsoPitchDeg = -6f,
                    RightShoulderAdvanceX = -0.8f,
                    FrontThighDeg = 24f,
                    FrontCalfDeg = 4f,
                    BackThighDeg = -24f,
                    BackCalfDeg = -20f,
                    RightUpperDeg = -24f,
                    RightLowerDeg = 26f,
                    BatonDeg = 48f,
                    LeftUpperDeg = 10f,
                    LeftLowerDeg = 68f
                },
                // F2: Vest Shatter Recoil Peak - Shoved -3.0px back, torso recoils -10 deg, arms fling open exposing torn vest, fragments scatter
                new GuardFramePose
                {
                    Label = "F2",
                    FrameIndex = 1,
                    PelvisOffsetX = -3.0f,
                    BodyDy = -0.5f,
                    TorsoPitchDeg = -10f,
                    RightShoulderAdvanceX = -1.0f,
                    FrontThighDeg = 26f,
                    FrontCalfDeg = -18f,
                    BackThighDeg = -30f,
                    BackCalfDeg = -24f,
                    RightUpperDeg = -32f,
                    RightLowerDeg = 22f,
                    BatonDeg = 40f,
                    LeftUpperDeg = -46f,
                    LeftLowerDeg = 16f
                },
                // F3: Balance Recovery Step - Stepping forward -1.5px, torso +2 deg, cracked vest visible, shards falling down
                new GuardFramePose
                {
                    Label = "F3",
                    FrameIndex = 2,
                    PelvisOffsetX = -1.5f,
                    BodyDy = -0.5f,
                    TorsoPitchDeg = 2f,
                    RightShoulderAdvanceX = 0f,
                    FrontThighDeg = 20f,
                    FrontCalfDeg = 6f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -16f,
                    RightUpperDeg = -18f,
                    RightLowerDeg = 30f,
                    BatonDeg = 44f,
                    LeftUpperDeg = -4f,
                    LeftLowerDeg = 60f
                },
                // F4: Broken-Vest Ready Return - Centered upright (+4 deg), visibly cracked stab-proof vest, ready for final hit
                new GuardFramePose
                {
                    Label = "F4",
                    FrameIndex = 3,
                    PelvisOffsetX = 0f,
                    BodyDy = 0.0f,
                    TorsoPitchDeg = 4f,
                    RightShoulderAdvanceX = 0f,
                    FrontThighDeg = 16f,
                    FrontCalfDeg = 4f,
                    BackThighDeg = -16f,
                    BackCalfDeg = -12f,
                    RightUpperDeg = -14f,
                    RightLowerDeg = 32f,
                    BatonDeg = 45f,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 62f
                }
            };
        }

        private static string AssembleArmorBreakFrame(Texture2D[] parts, GuardFramePose pose, out Color32[] outFrame)
        {
            const int PadY = 6;
            float torsoCCWDeg = -pose.TorsoPitchDeg;
            float centerX = 30.5f + pose.PelvisOffsetX;

            Vector2 baseHip = new Vector2(centerX, 26.0f + PadY);
            Vector2 frontHipPadded = new Vector2(baseHip.x + 0.5f, baseHip.y);
            Vector2 backHipPadded = new Vector2(baseHip.x - 0.5f, baseHip.y);

            // 1) Front (09/10) and Back (11/12) legs grounded evenly on Y=0
            Color32[] frontLegBuf = RenderTwoSegmentLimb(parts[8], ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg, parts[9], CalfLocalKnee, pose.FrontCalfDeg, frontHipPadded);
            Color32[] backLegBuf = RenderTwoSegmentLimb(parts[10], ThighLocalHip, ThighLocalKnee, pose.BackThighDeg, parts[11], CalfLocalKnee, pose.BackCalfDeg, backHipPadded);

            int frontShiftY = -GetMinOpaqueY(frontLegBuf);
            int backShiftY = -GetMinOpaqueY(backLegBuf);
            ShiftBufferY(frontLegBuf, frontShiftY);
            ShiftBufferY(backLegBuf, backShiftY);

            int primaryShiftY = Mathf.Min(frontShiftY, backShiftY);
            Vector2 waistWorld = new Vector2(centerX, baseHip.y + primaryShiftY + pose.BodyDy);
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.5f, waistWorld.y + 1.0f);
            Vector2 torsoPos = waistWorld;

            Vector2 frontShoulderLocal = TorsoLocalRightShoulderBase + new Vector2(pose.RightShoulderAdvanceX, 0f);
            Vector2 rightShoulderWorld = TransformLocalToWorld(frontShoulderLocal, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            Vector2 leftShoulderLocal = pose.LeftUpperDeg >= 10f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg <= -20f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            Color32[] buf = new Color32[FrameSize * FrameSize];

            // 2) Legs behind pelvis
            AlphaComposite(backLegBuf, buf);
            AlphaComposite(frontLegBuf, buf);

            // 3) Back Arm (Left arm 06/07 flung open on impact, then returning to front guard)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg);
            Color32[] leftArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], leftArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], leftArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(leftArmLayer, ColOutline);
            AlphaComposite(leftArmLayer, buf);

            // 4) Pelvis (03_Pelvis)
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.5f);

            // 5) Torso (02_Torso) with progressive jagged chest-plate slash & tear
            Texture2D damagedTorsoTex = BuildCrackedVestTexture(parts[1], pose.FrameIndex);
            BlitRotatedPart(damagedTorsoTex, buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);
            UnityEngine.Object.DestroyImmediate(damagedTorsoTex);

            // 6) Head (strictly 0-deg unrotated)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos) + new Vector2(0.6f, -0.4f);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 7) 16px Baton held down-back on recoil, returning to guard
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightLowerDeg);
            BlitRotatedPart(parts[7], buf, BatonLocalGrip, rightHandWorld, pose.BatonDeg);

            // 8) Front Right Arm with uninterrupted 1px #141215 separation outline over vest & baton grip
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, pose.RightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, pose.RightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            FillInteriorOnePixelHoles(buf);

            // 9) Detached vest armor shatter fragments & impact sparks in F1~F3
            Vector2 chestImpactWorld = TransformLocalToWorld(new Vector2(36.0f, 31.0f), TorsoLocalWaist, torsoCCWDeg, torsoPos);
            AddArmorShatterDebris(buf, chestImpactWorld, pose.FrameIndex);

            int finalMinY = GetMinOpaqueY(buf);
            if (finalMinY < FrameSize && finalMinY != 0)
            {
                ShiftBufferY(buf, -finalMinY);
            }

            MeasureBounds(buf, out int minX, out int maxX, out int minY, out int maxY);
            outFrame = buf;
            return $"Y=[{minY}..{maxY}],H={maxY - minY + 1},X=[{minX}..{maxX}]";

            Color32[] RenderTwoSegmentLimb(
                Texture2D thigh, Vector2 thighHipPivot, Vector2 thighKneePivot, float thighDeg,
                Texture2D calf, Vector2 calfKneePivot, float calfDeg,
                Vector2 rootHip)
            {
                Color32[] limb = new Color32[FrameSize * FrameSize];
                Vector2 kneeWorld = ComputeJointChild(rootHip, thighHipPivot, thighKneePivot, thighDeg);
                BlitRotatedPart(thigh, limb, thighHipPivot, rootHip, thighDeg, PartFilter.StripOutline);
                BlitRotatedPart(calf, limb, calfKneePivot, kneeWorld, calfDeg, PartFilter.StripOutline);
                FillInteriorOnePixelHoles(limb);
                AddLayerOutline(limb, ColOutline);
                return limb;
            }
        }

        private static Texture2D BuildCrackedVestTexture(Texture2D baseTorso, int frameIndex)
        {
            Texture2D copy = new Texture2D(baseTorso.width, baseTorso.height, TextureFormat.RGBA32, false);
            copy.filterMode = FilterMode.Point;
            Color32[] px = baseTorso.GetPixels32();
            int w = baseTorso.width;

            void PaintIfOpaque(int x, int y, Color32 col)
            {
                if (x < 0 || x >= w || y < 0 || y >= baseTorso.height) return;
                if (px[y * w + x].a > 128)
                {
                    px[y * w + x] = col;
                }
            }

            // Diagonal slash crack across the front-right olive vest plate (local chest x=30..36, y=27..34)
            // F1: initial bright flash crack; F2~F4: wider dark tear revealing undershirt + severed strap
            if (frameIndex == 0)
            {
                PaintIfOpaque(35, 33, ColSparkCore);
                PaintIfOpaque(34, 32, ColSparkAmber);
                PaintIfOpaque(33, 31, ColOutline);
                PaintIfOpaque(32, 30, ColUndershirt);
                PaintIfOpaque(31, 29, ColOutline);
                PaintIfOpaque(30, 28, ColArmorDark);
            }
            else
            {
                // Jagged wide diagonal vest tear exposing dark undershirt & broken plate border
                PaintIfOpaque(36, 33, ColArmorDark);
                PaintIfOpaque(35, 33, ColOutline);
                PaintIfOpaque(35, 32, ColUndershirt);
                PaintIfOpaque(34, 32, ColUndershirt);
                PaintIfOpaque(34, 31, ColOutline);
                PaintIfOpaque(33, 31, ColUndershirt);
                PaintIfOpaque(33, 30, ColUndershirt);
                PaintIfOpaque(32, 30, ColOutline);
                PaintIfOpaque(32, 29, ColUndershirt);
                PaintIfOpaque(31, 29, ColArmorDark);
                PaintIfOpaque(31, 28, ColOutline);
                PaintIfOpaque(30, 28, ColUndershirt);
                PaintIfOpaque(33, 33, ColBuckleSilver); // Chipped strap/buckle rim
                PaintIfOpaque(35, 30, ColArmorHi);
                PaintIfOpaque(32, 32, ColArmorHi);
            }

            copy.SetPixels32(px);
            copy.Apply(false, false);
            return copy;
        }

        private static void AddArmorShatterDebris(Color32[] buf, Vector2 impactWorld, int frameIndex)
        {
            void TryPlot(int x, int y, Color32 col)
            {
                if (x >= 1 && x < FrameSize - 1 && y >= 1 && y < FrameSize - 1 && buf[y * FrameSize + x].a < 128)
                {
                    buf[y * FrameSize + x] = col;
                }
            }

            int ix = Mathf.RoundToInt(impactWorld.x);
            int iy = Mathf.RoundToInt(impactWorld.y);

            if (frameIndex == 0)
            {
                // F1: Impact spark burst + flying shattered vest plate & silver buckle fragments
                TryPlot(ix + 2, iy + 2, ColSparkCore);
                TryPlot(ix + 3, iy + 3, ColSparkAmber);
                TryPlot(ix + 4, iy + 2, ColArmorHi);
                TryPlot(ix + 5, iy + 2, ColArmorBase);
                TryPlot(ix + 3, iy - 1, ColBuckleSilver);
                TryPlot(ix + 5, iy - 2, ColSparkAmber);
            }
            else if (frameIndex == 1)
            {
                // F2: Larger recognizable vest shards & silver buckle flying outward & downward
                TryPlot(ix + 5, iy + 2, ColArmorHi);
                TryPlot(ix + 6, iy + 2, ColArmorBase);
                TryPlot(ix + 6, iy + 1, ColOutline);
                TryPlot(ix + 7, iy - 2, ColBuckleSilver);
                TryPlot(ix + 8, iy - 2, ColArmorHi);
                TryPlot(ix + 5, iy - 6, ColArmorHi);
                TryPlot(ix + 6, iy - 6, ColArmorDark);
            }
            else if (frameIndex == 2)
            {
                // F3: Trailing armor chips dropping toward floor
                TryPlot(ix + 6, iy - 9, ColArmorHi);
                TryPlot(ix + 7, iy - 9, ColArmorDark);
                TryPlot(ix + 4, iy - 13, ColBuckleSilver);
            }
        }

        // =====================================================================
        // Blit, Transform & Cleanup Utilities
        // =====================================================================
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
                    if (filter == PartFilter.StripOutline && c.r <= 21 && c.g <= 19 && c.b <= 22 && c.r >= c.g && c.b >= c.g) continue;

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

        private static int GetMinOpaqueY(Color32[] buf)
        {
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (buf[y * FrameSize + x].a >= 128)
                        return y;
            return FrameSize;
        }

        private static void ShiftBufferY(Color32[] buf, int deltaY)
        {
            if (deltaY == 0) return;
            Color32[] shifted = new Color32[FrameSize * FrameSize];
            for (int y = 0; y < FrameSize; y++)
            {
                int ny = y + deltaY;
                if (ny < 0 || ny >= FrameSize) continue;
                Array.Copy(buf, y * FrameSize, shifted, ny * FrameSize, FrameSize);
            }
            Array.Copy(shifted, buf, buf.Length);
        }

        private static void MeasureBounds(Color32[] buf, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = FrameSize;
            maxX = -1;
            minY = FrameSize;
            maxY = -1;

            for (int y = 0; y < FrameSize; y++)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (buf[y * FrameSize + x].a >= 128)
                    {
                        if (x < minX) minX = x;
                        if (x > maxX) maxX = x;
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
        }

        // =====================================================================
        // Sheet Export, Importer Slicing & 4x Preview Sheet
        // =====================================================================
        private static void ConfigureGuardSheetImporter(string assetPath)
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
            importer.npotScale = TextureImporterNPOTScale.None;

            SpriteMetaData[] metas = new SpriteMetaData[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = $"Enemy_Baton_Guard_{i}",
                    rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                    alignment = (int)SpriteAlignment.BottomCenter,
                    pivot = new Vector2(0.5f, 0f)
                };
            }

            #pragma warning disable CS0618
            importer.spritesheet = metas;
            #pragma warning restore CS0618
            importer.SaveAndReimport();
        }

        private static void BuildPreviewSheet(Color32[][] frames, GuardFramePose[] poses)
        {
            int pw = SheetWidth * PreviewScale;   // 1024
            int ph = SheetHeight * PreviewScale;  // 256
            Color32[] preview = new Color32[pw * ph];

            Color32 bgA = new Color32(34, 37, 44, 255);
            Color32 bgB = new Color32(42, 46, 54, 255);
            Color32 dividerCol = new Color32(95, 102, 118, 255);
            Color32 groundCol = new Color32(46, 224, 112, 255);
            Color32 crownCol = new Color32(236, 126, 118, 255);
            Color32 labelCol = new Color32(248, 248, 250, 255);

            for (int y = 0; y < ph; y++)
            {
                int cy = y / 16;
                for (int x = 0; x < pw; x++)
                {
                    int cx = x / 16;
                    preview[y * pw + x] = ((cx + cy) & 1) == 0 ? bgA : bgB;
                }
            }

            for (int f = 0; f < FrameCount; f++)
            {
                int cellX = f * FrameSize * PreviewScale;
                Color32[] frame = frames[f];
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 srcCol = frame[sy * FrameSize + sx];
                        if (srcCol.a < 128) continue;
                        for (int py = 0; py < PreviewScale; py++)
                        {
                            int dy = sy * PreviewScale + py;
                            for (int px = 0; px < PreviewScale; px++)
                            {
                                int dx = cellX + sx * PreviewScale + px;
                                preview[dy * pw + dx] = srcCol;
                            }
                        }
                    }
                }
            }

            for (int y = 0; y < 3; y++)
                for (int x = 0; x < pw; x++)
                    preview[y * pw + x] = groundCol;

            int crownPy = StandingCrownY * PreviewScale;
            if (crownPy < ph - 1)
            {
                for (int x = 0; x < pw; x++)
                {
                    if ((x / 8) % 2 == 0)
                    {
                        preview[crownPy * pw + x] = crownCol;
                        preview[(crownPy + 1) * pw + x] = crownCol;
                    }
                }
            }

            for (int f = 0; f < FrameCount; f++)
            {
                int cellX = f * FrameSize * PreviewScale;
                if (f > 0)
                {
                    for (int y = 0; y < ph; y++)
                        preview[y * pw + cellX] = dividerCol;
                }
                DrawLabel(preview, pw, ph, cellX + 10, ph - 26, poses[f].Label, labelCol, 3);
            }

            SavePng(preview, pw, ph, ToAbsolutePath(PreviewRelPath));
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
            byte[] pngBytes = tex.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(tex);

            string tmpPath = absPath + ".tmp";
            File.WriteAllBytes(tmpPath, pngBytes);
            for (int attempt = 0; attempt < 5; attempt++)
            {
                try
                {
                    if (File.Exists(absPath))
                    {
                        File.Replace(tmpPath, absPath, null, true);
                    }
                    else
                    {
                        File.Move(tmpPath, absPath);
                    }
                    return;
                }
                catch (IOException) when (attempt < 4)
                {
                    System.Threading.Thread.Sleep(50);
                }
            }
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
                                if (px >= 0 && px < w) buf[py * w + px] = color;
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
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x08, 0x10, 0x1F };
                case '3': return new byte[] { 0x1E, 0x01, 0x01, 0x0E, 0x01, 0x01, 0x1E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                default: return new byte[7];
            }
        }
    }
}
