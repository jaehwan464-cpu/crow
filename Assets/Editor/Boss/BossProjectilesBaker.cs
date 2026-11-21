#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace Crow.Editor.Boss
{
    public static class BossProjectilesBaker
    {
        private const int SwW = 48;
        private const int SwH = 56;
        private const int BatonW = 48;
        private const int BatonH = 48;

        [MenuItem("Crow/Sprites/Boss/5b. Bake Boss Projectiles (Shockwave & Thrown Baton)")]
        public static void BakeProjectiles()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[BossProjectiles] Stop PlayMode before baking sprites.");
                return;
            }

            BossRigCore.BossPartsKit kit = BossRigCore.BuildPartsKit();

            // 1. Shockwave projectile (4f, 48x56, BottomCenter @ 64 PPU -> matches 0.55x0.8 BoxCollider2D!)
            Color32[][] shockwaveFrames = BuildShockwaveFrames();
            ExportSheet("Boss_Projectile_Shockwave", shockwaveFrames, SwW, SwH,
                SpriteAlignment.BottomCenter, 0.5f, 0f);

            // 2. Thrown Baton projectile (4f, 48x48, Center @ 64 PPU -> smooth 1080 deg/s rotation around center!)
            Color32[][] batonFrames = BuildThrownBatonFrames(kit);
            ExportSheet("Boss_Projectile_ThrownBaton", batonFrames, BatonW, BatonH,
                SpriteAlignment.Center, 0.5f, 0.5f);

            // Pad baton frames into 48x56 strictly for clean aligned preview grid rendering
            Color32[][] batonPreviewPadded = new Color32[batonFrames.Length][];
            for (int f = 0; f < batonFrames.Length; f++)
            {
                batonPreviewPadded[f] = new Color32[SwW * SwH];
                BossRigCore.BlitBuffer(batonFrames[f], BatonW, BatonH, batonPreviewPadded[f], 0, 4, SwW);
            }

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage5_projectiles_v1.png",
                new[]
                {
                    "PHASE 2 SHOCKWAVE PROJECTILE (+X FLOOR BLADE, 4F)",
                    "BERSERK THROWN SHOCK-BATON PROJECTILE (4F)"
                },
                new[] { shockwaveFrames, batonPreviewPadded },
                scale: 3,
                frameW: SwW,
                frameH: SwH,
                drawRefLines: false);

            AssetDatabase.Refresh();
            Debug.Log("[BossProjectiles] Baked Boss_Projectile_Shockwave (48x56, 4f) & Boss_Projectile_ThrownBaton (48x48, 4f)! SceneDirty=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty);
        }

        private static void ExportSheet(
            string animName,
            Color32[][] frames,
            int cellW,
            int cellH,
            SpriteAlignment alignment,
            float pivotX,
            float pivotY)
        {
            int sheetW = cellW * frames.Length;
            Color32[] sheet = new Color32[sheetW * cellH];
            for (int f = 0; f < frames.Length; f++)
            {
                BossRigCore.BlitBuffer(frames[f], cellW, cellH, sheet, f * cellW, 0, sheetW);
            }

            string relPath = $"{BossRigCore.SheetsDir}/{animName}.png";
            BossRigCore.SavePng(sheet, sheetW, cellH, BossRigCore.ToAbsolutePath(relPath));
            BossRigCore.ConfigureSlicedSheet(relPath, animName, frames.Length, cellW, cellH, alignment, pivotX, pivotY);
        }

        private static Color32[][] BuildShockwaveFrames()
        {
            // Electric Cyan / White-Hot Floor Shockwave Crescent traveling RIGHT (+X), grounded at Y=0!
            Color32 cOut = new Color32(0x0D, 0x3E, 0x6E, 0xF5);
            Color32 cDeep = new Color32(0x16, 0x8E, 0xD8, 0xFA);
            Color32 cCyan = new Color32(0x36, 0xEB, 0xFF, 0xFF);
            Color32 cCore = new Color32(0xEA, 0xFF, 0xFF, 0xFF);
            Color32 cSpark = new Color32(0x9E, 0xFA, 0xFF, 0xE6);

            var frames = new Color32[4][];
            for (int f = 0; f < 4; f++)
            {
                var buf = new Color32[SwW * SwH];
                float pulse = (f % 2 == 0) ? 1f : -1f;
                float crestH = 38f + (f == 1 ? 2f : (f == 3 ? -1f : 0f));

                // Draw swept curved blade profile from ground Y=1 up to Y=crestH
                for (int y = 1; y <= Mathf.RoundToInt(crestH); y++)
                {
                    float u = y / crestH; // 0 = floor base, 1 = forward-leaning razor tip
                    // Swept crescent curve: leans strongly forward (+X) near middle, curls into razor-sharp top point
                    float frontX = 33f + Mathf.Sin(u * Mathf.PI * 0.72f) * 9.0f - u * u * 3.0f;
                    float thickness = Mathf.Lerp(16.0f, 1.2f, u * u) + ((y + f * 3) % 5 == 0 && u < 0.78f ? 1.0f : 0f);
                    float backX = frontX - thickness;

                    int ix0 = Mathf.Max(2, Mathf.FloorToInt(backX));
                    int ix1 = Mathf.Min(SwW - 2, Mathf.CeilToInt(frontX));
                    for (int x = ix0; x <= ix1; x++)
                    {
                        float distFromFront = frontX - x;
                        Color32 col;
                        if (distFromFront < 2.2f && y < crestH - 1f) col = cCore;
                        else if (distFromFront < 5.5f) col = cCyan;
                        else if (x <= ix0 + 1 || y >= crestH - 1f) col = cOut;
                        else col = cDeep;

                        buf[y * SwW + x] = col;
                    }
                }

                // Bright ground-skimming foot & trailing energy wake (Y=0..8, X=5..36)
                for (int x = 5 + f; x <= 37; x++)
                {
                    int hWake = (x < 16) ? (2 + ((x + f) % 3)) : 4;
                    for (int y = 0; y <= hWake; y++)
                    {
                        if (buf[y * SwW + x].a == 0)
                        {
                            buf[y * SwW + x] = (y <= 2 && x > 14) ? cCore : ((x < 12) ? cDeep : cCyan);
                        }
                    }
                }

                // Dynamic jagged electric arcs & trailing plasma wisps that animate smoothly across F1..F4
                int[,] arcOffsets =
                {
                    { 14, 16, 10, 22, 16, 29, 7, 10 },
                    { 12, 19, 17, 26, 11, 33, 4, 14 },
                    { 16, 13, 11, 20, 18, 28, 9, 12 },
                    { 13, 21, 15, 29, 9, 25, 6, 15 }
                };
                for (int k = 0; k < 4; k++)
                {
                    int sx = arcOffsets[f, k * 2];
                    int sy = arcOffsets[f, k * 2 + 1];
                    BossRigCore.FillSolidBox(buf, SwW, SwH, sx - 1, sy, sx + 1, sy + 1, k < 2 ? cCore : cSpark);
                    BossRigCore.SetPixelSafe(buf, SwW, SwH, sx - 2, sy + Mathf.RoundToInt(pulse), cDeep);
                }

                BossRigCore.ApplySilhouetteOutline(buf, SwW, SwH, cOut);
                frames[f] = buf;
            }
            return frames;
        }

        private static Color32[][] BuildThrownBatonFrames(BossRigCore.BossPartsKit kit)
        {
            // Center-pivoted 48x48 Thrown Industrial Shock-Baton + Berserk Crimson/Amber High-Voltage Arcs
            Color32 cArcCore = new Color32(0xFF, 0xF6, 0xBE, 0xFF);
            Color32 cArcAmber = new Color32(0xFF, 0x8C, 0x24, 0xF5);
            Color32 cArcRed = new Color32(0xFF, 0x36, 0x1E, 0xEA);

            var frames = new Color32[4][];
            for (int f = 0; f < 4; f++)
            {
                var buf = new Color32[BatonW * BatonH];

                // Baton height in BuildBatonPart(false) spans Y=2..35 with grip pivot (6.5, 6.5) -> midpoint is Y=18.5 (+12 from pivot).
                // Place pivot at (24, 12) so full 34px baton spans Y=[7..41] centered cleanly at (24, 24)!
                BossRigCore.DrawPart(buf, BatonW, BatonH, kit.Baton, new Vector2(24f, 12f), 0f);

                // Berserk crimson-amber electrical overload arcs crackling on tip & guard across F1..F4
                // Glowing tip cap + amber corona
                BossRigCore.FillSolidBox(buf, BatonW, BatonH, 22, 39, 25, 41, (f % 2 == 0) ? cArcCore : cArcAmber);

                // Connected crackling lightning filaments flanking baton shock tip
                int[,] bolts =
                {
                    { 21, 35, 19, 36, 18, 38, 17, 40 },
                    { 21, 30, 18, 31, 17, 33, 19, 35 },
                    { 26, 33, 29, 35, 30, 37, 28, 39 },
                    { 26, 26, 29, 28, 31, 29, 29, 31 }
                };
                int bA = f % 4;
                int bB = (f + 2) % 4;
                for (int bIdx = 0; bIdx < 2; bIdx++)
                {
                    int b = (bIdx == 0) ? bA : bB;
                    for (int seg = 0; seg < 3; seg++)
                    {
                        int x0 = bolts[b, seg * 2];
                        int y0 = bolts[b, seg * 2 + 1];
                        int x1 = bolts[b, (seg + 1) * 2];
                        int y1 = bolts[b, (seg + 1) * 2 + 1];
                        int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
                        for (int s = 0; s <= steps; s++)
                        {
                            int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, s / (float)Mathf.Max(1, steps)));
                            int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, s / (float)Mathf.Max(1, steps)));
                            Color32 col = (seg == 1) ? cArcCore : (seg == 0 ? cArcRed : cArcAmber);
                            BossRigCore.SetPixelSafe(buf, BatonW, BatonH, px, py, col);
                        }
                    }
                }

                // Subtle red-amber spin trail wisps near opposite ends
                int topFxX = (f == 0 || f == 3) ? 16 : 30;
                int botFxX = (f == 0 || f == 3) ? 30 : 16;
                BossRigCore.FillSolidBox(buf, BatonW, BatonH, topFxX, 41, topFxX + 2, 41, cArcAmber);
                BossRigCore.FillSolidBox(buf, BatonW, BatonH, botFxX, 8, botFxX + 2, 8, cArcRed);

                frames[f] = buf;
            }
            return frames;
        }
    }
}
#endif
