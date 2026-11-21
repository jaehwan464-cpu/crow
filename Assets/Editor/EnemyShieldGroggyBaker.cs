using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame Groggy (Guard Broken / Shield Flung Aside -> Collapsed Stagger) baker for Enemy_Shield.
    /// Outputs Enemy_Shield_Groggy.png (384x64, PPU=64, Point, 6 sliced BottomCenter frames)
    /// and a 4x preview at preview_shield_groggy_v1.png (1536x256).
    /// Does not modify any scene objects, animators, prefabs, or runtime scripts.
    /// </summary>
    public static class EnemyShieldGroggyBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const int SheetHeight = FrameSize;             // 64
        private const int PreviewScale = 4;
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Shield/Parts";
        private const string GroggySheetRelPath = "Assets/Sprites/Enemies/Shield/Sheets/Enemy_Shield_Groggy.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Shield/preview_shield_groggy_v1.png";

        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(31.5f, 28.5f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(31.5f, 23.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(31.5f, 38.5f);
        private static readonly Vector2 TorsoLocalRightShoulder = new Vector2(28.5f, 37.2f);
        private static readonly Vector2 TorsoLocalLeftShoulder = new Vector2(33.5f, 36.8f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(31.5f, 33.5f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(31.5f, 36.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(31.5f, 29.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(31.5f, 36.5f);

        private static readonly Vector2 ShieldLocalGrip = new Vector2(27.0f, 32.0f);

        private static readonly Vector2 ThighLocalHip = new Vector2(31.0f, 36.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(31.0f, 26.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(31.0f, 40.5f);

        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);
        private static readonly Color32 ColBreakSparkWhite = new Color32(0xFF, 0xFC, 0xE6, 0xFF);
        private static readonly Color32 ColBreakSparkGold = new Color32(0xFF, 0xD2, 0x3F, 0xFF);
        private static readonly Color32 ColBreakSparkAmber = new Color32(0xF0, 0x7A, 0x1E, 0xFF);

        private enum PartFilter
        {
            None,
            StripOutline
        }

        private struct GroggyFramePose
        {
            public string Label;
            public int FrameIndex;
            public float BodyShiftX;
            public float TorsoPitchDeg;    // (+) = hunch forward (+X), (-) = blasted backward (-X)
            public float HeadOffsetY;
            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;
            public float LeftUpperDeg;
            public float LeftLowerDeg;
            public Vector2 ShieldWorldOffsetFromTorso;
            public float ShieldAngleCCW;
            public bool ShowBreakSparks;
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
            "08_Shield.png",
            "09_Leg_Front_Thigh.png",
            "10_Leg_Front_Calf.png",
            "11_Leg_Back_Thigh.png",
            "12_Leg_Back_Calf.png"
        };

        [MenuItem("Crow/Sprites/Bake Enemy Shield Groggy Sheet")]
        public static void Bake()
        {
            string absPartsDir = ToAbsolutePath(PartsRelDir);
            Texture2D[] diskParts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                diskParts[i] = LoadPng(Path.Combine(absPartsDir, PartFileNames[i]));
            }

            GroggyFramePose[] poses = BuildGroggyPoses();
            Color32[][] frameBuffers = new Color32[FrameCount][];
            Color32[] sheetPixels = new Color32[SheetWidth * SheetHeight];
            List<string> frameLogs = new List<string>(FrameCount);

            for (int f = 0; f < FrameCount; f++)
            {
                string metrics = AssembleGroggyFrame(diskParts, poses[f], out frameBuffers[f]);
                BlitFrame(frameBuffers[f], sheetPixels, f * FrameSize, SheetWidth);
                frameLogs.Add($"F{f + 1}({poses[f].Label}):{metrics}");
            }

            SavePng(sheetPixels, SheetWidth, SheetHeight, ToAbsolutePath(GroggySheetRelPath));
            AssetDatabase.ImportAsset(GroggySheetRelPath, ImportAssetOptions.ForceUpdate);
            ConfigureGroggySheetImporter(GroggySheetRelPath);

            BuildPreviewSheet(frameBuffers, poses);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            foreach (Texture2D tex in diskParts)
            {
                UnityEngine.Object.DestroyImmediate(tex);
            }

            Debug.Log($"[EnemyShieldGroggyBaker] Baked 6-frame Groggy -> {GroggySheetRelPath} & preview -> {PreviewRelPath}\n" +
                      $"{string.Join(" | ", frameLogs)} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static GroggyFramePose[] BuildGroggyPoses()
        {
            // Shield gets knocked violently aside behind his flank (-X) leaving his whole chest/head wide open,
            // and knees buckle into an exhausted collapsed stagger.
            return new[]
            {
                // F1: Guard Shattered! Shield ripped wide to rear-left flank, upper body blasted back & open
                new GroggyFramePose
                {
                    Label = "F1",
                    FrameIndex = 0,
                    BodyShiftX = 2.0f,
                    TorsoPitchDeg = -9.0f,
                    HeadOffsetY = 0.0f,
                    FrontThighDeg = 34f,
                    FrontCalfDeg = -6f,
                    BackThighDeg = -32f,
                    BackCalfDeg = -18f,
                    LeftUpperDeg = 46f,
                    LeftLowerDeg = 78f,
                    ShieldWorldOffsetFromTorso = new Vector2(-11.5f, 3.2f),
                    ShieldAngleCCW = 22.0f,
                    ShowBreakSparks = true
                },
                // F2: Stumble & Balance Loss - Shield flung aside, knees beginning to buckle
                new GroggyFramePose
                {
                    Label = "F2",
                    FrameIndex = 1,
                    BodyShiftX = 1.5f,
                    TorsoPitchDeg = 10.0f,
                    HeadOffsetY = -0.6f,
                    FrontThighDeg = 52f,
                    FrontCalfDeg = -10f,
                    BackThighDeg = -28f,
                    BackCalfDeg = -44f,
                    LeftUpperDeg = 36f,
                    LeftLowerDeg = 60f,
                    ShieldWorldOffsetFromTorso = new Vector2(-12.5f, 4.4f),
                    ShieldAngleCCW = 28.0f,
                    ShowBreakSparks = false
                },
                // F3: Deep Knee-Buckle Collapse - Both feet planted low, posture completely breaks down
                new GroggyFramePose
                {
                    Label = "F3",
                    FrameIndex = 2,
                    BodyShiftX = 2.5f,
                    TorsoPitchDeg = 24.0f,
                    HeadOffsetY = -1.3f,
                    FrontThighDeg = 66f,
                    FrontCalfDeg = -6f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -62f,
                    LeftUpperDeg = 20f,
                    LeftLowerDeg = 32f,
                    ShieldWorldOffsetFromTorso = new Vector2(-12.8f, 6.2f),
                    ShieldAngleCCW = 30.0f,
                    ShowBreakSparks = false
                },
                // F4: Lowest Collapsed Stagger Hold - Crown collapsed ~10px below standing, chest & head wide open
                new GroggyFramePose
                {
                    Label = "F4",
                    FrameIndex = 3,
                    BodyShiftX = 2.8f,
                    TorsoPitchDeg = 28.0f,
                    HeadOffsetY = -1.6f,
                    FrontThighDeg = 70f,
                    FrontCalfDeg = -8f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -66f,
                    LeftUpperDeg = 14f,
                    LeftLowerDeg = 22f,
                    ShieldWorldOffsetFromTorso = new Vector2(-12.5f, 6.8f),
                    ShieldAngleCCW = 32.0f,
                    ShowBreakSparks = false
                },
                // F5: Dizzy Heave - Weak exhausted sway up without recovering guard
                new GroggyFramePose
                {
                    Label = "F5",
                    FrameIndex = 4,
                    BodyShiftX = 2.2f,
                    TorsoPitchDeg = 20.0f,
                    HeadOffsetY = -1.1f,
                    FrontThighDeg = 62f,
                    FrontCalfDeg = -6f,
                    BackThighDeg = -24f,
                    BackCalfDeg = -58f,
                    LeftUpperDeg = 22f,
                    LeftLowerDeg = 36f,
                    ShieldWorldOffsetFromTorso = new Vector2(-12.6f, 5.8f),
                    ShieldAngleCCW = 28.0f,
                    ShowBreakSparks = false
                },
                // F6: Slumped Open Hold - Relapses back into deep collapsed stagger
                new GroggyFramePose
                {
                    Label = "F6",
                    FrameIndex = 5,
                    BodyShiftX = 2.7f,
                    TorsoPitchDeg = 26.0f,
                    HeadOffsetY = -1.5f,
                    FrontThighDeg = 68f,
                    FrontCalfDeg = -8f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -64f,
                    LeftUpperDeg = 16f,
                    LeftLowerDeg = 26f,
                    ShieldWorldOffsetFromTorso = new Vector2(-12.5f, 6.5f),
                    ShieldAngleCCW = 31.0f,
                    ShowBreakSparks = false
                }
            };
        }

        private static string AssembleGroggyFrame(Texture2D[] parts, GroggyFramePose pose, out Color32[] outFrame)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];

            float torsoCCWDeg = -pose.TorsoPitchDeg;
            Vector2 waistWorld = new Vector2(31.5f + pose.BodyShiftX, 26.0f);
            Vector2 pelvisWorld = new Vector2(waistWorld.x + 0.3f, waistWorld.y - 0.5f);
            Vector2 torsoPos = waistWorld;

            // Pad legs +7px so knee-buckle depth settles feet accurately at Y=0 without squishing pelvis
            const float padY = 7.0f;
            Vector2 backHipWorld = new Vector2(pelvisWorld.x - 0.1f, pelvisWorld.y - 1.5f + padY);
            Vector2 frontHipWorld = new Vector2(pelvisWorld.x + 0.4f, pelvisWorld.y - 1.5f + padY);

            Color32[] backLegLayer = new Color32[FrameSize * FrameSize];
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts[10], backLegLayer, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts[11], backLegLayer, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            Color32[] frontLegLayer = new Color32[FrameSize * FrameSize];
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts[8], frontLegLayer, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts[9], frontLegLayer, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            int rawMinY = Mathf.Min(GetMinOpaqueY(backLegLayer), GetMinOpaqueY(frontLegLayer));
            int legShiftY = -rawMinY;
            ShiftBufferY(backLegLayer, legShiftY);
            ShiftBufferY(frontLegLayer, legShiftY);

            float bodyLift = legShiftY + padY;
            waistWorld.y += bodyLift;
            pelvisWorld.y += bodyLift;
            torsoPos.y += bodyLift;

            Vector2 rightShoulderWorld = TransformLocalToWorld(TorsoLocalRightShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);
            Vector2 leftShoulderWorld = TransformLocalToWorld(TorsoLocalLeftShoulder, TorsoLocalWaist, torsoCCWDeg, torsoPos);

            // Shield knocked violently aside (-X flank), right arm reaches behind shield's inner grip
            Vector2 shieldWorldPos = torsoPos + pose.ShieldWorldOffsetFromTorso;
            Vector2 rightGripTarget = new Vector2(shieldWorldPos.x - 0.5f, shieldWorldPos.y + 4.0f);
            SolveTwoBoneIK(
                rightShoulderWorld,
                rightGripTarget,
                6.8f,
                7.2f,
                bendSign: 1f,
                out float rightUpperDeg,
                out float rightLowerDeg,
                out Vector2 rightElbowWorld);

            // 1) Back leg
            AlphaComposite(backLegLayer, buf);

            // 2) Flailing/Slack Left Arm on far side (torso chest stays visible and exposed!)
            Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg);
            Color32[] backArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[5], backArmLayer, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[6], backArmLayer, ArmLoLocalElbow, leftElbowWorld, pose.LeftLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(backArmLayer, ColOutline);
            AlphaComposite(backArmLayer, buf);

            // 3) Pelvis & Front buckled leg
            BlitRotatedPart(parts[2], buf, PelvisLocalBelt, pelvisWorld, torsoCCWDeg * 0.45f);
            AlphaComposite(frontLegLayer, buf);

            // 4) Exposed Armored Torso (zero shield coverage!)
            BlitRotatedPart(parts[1], buf, TorsoLocalWaist, torsoPos, torsoCCWDeg);

            // 5) Head sagging forward/down in shock/exhaustion (0-deg crisp pixels)
            Vector2 neckAnchor = TransformLocalToWorld(TorsoLocalNeck, TorsoLocalWaist, torsoCCWDeg, torsoPos)
                               + new Vector2(1.0f, pose.HeadOffsetY);
            StampUnrotatedExact(parts[0], buf, HeadLocalBottomCenter, neckAnchor);

            // 6) Front Right Arm reaching BEHIND shield grip, then Heavy Shield outer face drawn over grip!
            Color32[] frontArmLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[3], frontArmLayer, ArmUpLocalShoulder, rightShoulderWorld, rightUpperDeg, PartFilter.StripOutline);
            BlitRotatedPart(parts[4], frontArmLayer, ArmLoLocalElbow, rightElbowWorld, rightLowerDeg, PartFilter.StripOutline);
            AddLayerOutline(frontArmLayer, ColOutline);
            AlphaComposite(frontArmLayer, buf);

            Color32[] shieldLayer = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(parts[7], shieldLayer, ShieldLocalGrip, shieldWorldPos, pose.ShieldAngleCCW);
            int shieldPreMinY = GetMinOpaqueY(shieldLayer);
            int bodyPreMinY = GetMinOpaqueY(buf);
            AlphaComposite(shieldLayer, buf);

            // 7) F1 DashSlash Guard-Break golden spark burst where guard tore open
            if (pose.ShowBreakSparks)
            {
                Color32[] sparkLayer = new Color32[FrameSize * FrameSize];
                DrawGuardBreakSparks(sparkLayer, Mathf.RoundToInt(torsoPos.x + 6), Mathf.RoundToInt(torsoPos.y + 10));
                AlphaComposite(sparkLayer, buf);
            }

            FillInteriorOnePixelHoles(buf);
            AlignFrameMinY(buf, 0, out int minX, out int maxX, out int minY, out int maxY, out string feetSpan);
            int shieldAlignedMinY = shieldPreMinY - Mathf.Min(shieldPreMinY, bodyPreMinY);

            outFrame = buf;
            return $"X=[{minX}..{maxX}] Y=[{minY}..{maxY}],H={maxY - minY + 1},Feet={feetSpan},ShY={shieldAlignedMinY}";
        }

        private static void DrawGuardBreakSparks(Color32[] layer, int cx, int cy)
        {
            SetPixelSafe(layer, cx, cy, ColBreakSparkWhite);
            SetPixelSafe(layer, cx + 1, cy + 1, ColBreakSparkGold);
            SetPixelSafe(layer, cx + 2, cy + 2, ColBreakSparkAmber);
            SetPixelSafe(layer, cx + 3, cy, ColBreakSparkGold);
            SetPixelSafe(layer, cx + 4, cy, ColBreakSparkAmber);
            SetPixelSafe(layer, cx - 2, cy + 3, ColBreakSparkGold);
            SetPixelSafe(layer, cx - 3, cy + 4, ColBreakSparkAmber);
            SetPixelSafe(layer, cx + 1, cy - 3, ColBreakSparkGold);
            SetPixelSafe(layer, cx + 2, cy - 4, ColBreakSparkAmber);
        }

        private static void SetPixelSafe(Color32[] layer, int x, int y, Color32 col)
        {
            if (x >= 0 && x < FrameSize && y >= 0 && y < FrameSize)
            {
                layer[y * FrameSize + x] = col;
            }
        }

        private static void SolveTwoBoneIK(
            Vector2 shoulderWorld,
            Vector2 handTarget,
            float L1,
            float L2,
            float bendSign,
            out float upperDegCCW,
            out float lowerDegCCW,
            out Vector2 elbowWorld)
        {
            Vector2 d = handTarget - shoulderWorld;
            float dist = d.magnitude;
            float maxReach = L1 + L2 - 0.1f;
            float minReach = Mathf.Abs(L1 - L2) + 0.1f;
            float r = Mathf.Clamp(dist, minReach, maxReach);

            float dirDeg = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            float cosA = Mathf.Clamp((L1 * L1 + r * r - L2 * L2) / (2f * L1 * r), -1f, 1f);
            float angleA = Mathf.Acos(cosA) * Mathf.Rad2Deg;

            float upperWorldAngleDeg = dirDeg + bendSign * angleA;
            upperDegCCW = upperWorldAngleDeg + 90f;

            elbowWorld = ComputeJointChild(shoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, upperDegCCW);
            Vector2 forearmVec = handTarget - elbowWorld;
            float lowerWorldAngleDeg = Mathf.Atan2(forearmVec.y, forearmVec.x) * Mathf.Rad2Deg;
            lowerDegCCW = lowerWorldAngleDeg + 90f;
        }

        // =====================================================================
        // Helpers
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

        private static void AlignFrameMinY(Color32[] buf, int targetMinY, out int minX, out int maxX, out int minY, out int maxY, out string feetSpan)
        {
            int curMinY = GetMinOpaqueY(buf);
            if (curMinY < FrameSize && curMinY != targetMinY)
            {
                ShiftBufferY(buf, targetMinY - curMinY);
            }

            minX = FrameSize;
            maxX = -1;
            minY = FrameSize;
            maxY = -1;
            int feetMinX = FrameSize;
            int feetMaxX = -1;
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
                        if (y <= targetMinY + 1)
                        {
                            if (x < feetMinX) feetMinX = x;
                            if (x > feetMaxX) feetMaxX = x;
                        }
                    }
                }
            }
            feetSpan = feetMaxX >= feetMinX ? $"[{feetMinX}..{feetMaxX}]" : "[]";
        }

        private static void ConfigureGroggySheetImporter(string assetPath)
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
                    name = $"Enemy_Shield_Groggy_{i}",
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

        private static void BuildPreviewSheet(Color32[][] frames, GroggyFramePose[] poses)
        {
            int cellW = FrameSize * PreviewScale;
            int pw = cellW * FrameCount;
            int ph = FrameSize * PreviewScale;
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
                int cellX = f * cellW;
                Color32[] frame = frames[f];
                for (int sy = 0; sy < FrameSize; sy++)
                {
                    for (int sx = 0; sx < FrameSize; sx++)
                    {
                        Color32 c = frame[sy * FrameSize + sx];
                        if (c.a < 128) continue;
                        for (int py = 0; py < PreviewScale; py++)
                        {
                            int dy = sy * PreviewScale + py;
                            for (int px = 0; px < PreviewScale; px++)
                            {
                                int dx = cellX + sx * PreviewScale + px;
                                preview[dy * pw + dx] = c;
                            }
                        }
                    }
                }
                if (f > 0)
                {
                    for (int y = 0; y < ph; y++) preview[y * pw + cellX] = dividerCol;
                }
                DrawLabel(preview, pw, ph, cellX + 10, ph - 24, poses[f].Label, labelCol, 3);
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
                        File.Replace(tmpPath, absPath, null, true);
                    else
                        File.Move(tmpPath, absPath);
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
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x0E, 0x10, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                default: return new byte[7];
            }
        }
    }
}
