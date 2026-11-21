#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Crow.Editor.Boss
{
    public static class AllBulletsBaker
    {
        private const int CellW = 48;
        private const int CellH = 16;
        private const string ProjSheetsDir = "Assets/Sprites/Projectiles/Sheets";
        private const string ProjPreviewsDir = "Assets/Sprites/Projectiles/Previews";

        private struct StreakPalette
        {
            public Color32 HaloFade;
            public Color32 SheathDark;
            public Color32 SheathMid;
            public Color32 GlowBright;
            public Color32 HotCore;
            public Color32 LeadTip;
        }

        private static readonly StreakPalette PalEnemyBallistic = new StreakPalette
        {
            HaloFade = new Color32(0x7A, 0x16, 0x12, 0x98),
            SheathDark = new Color32(0xC8, 0x26, 0x18, 0xE6),
            SheathMid = new Color32(0xFF, 0x6A, 0x1E, 0xFA),
            GlowBright = new Color32(0xFF, 0xC8, 0x48, 0xFF),
            HotCore = new Color32(0xFF, 0xFC, 0xDC, 0xFF),
            LeadTip = new Color32(0xFF, 0xFF, 0xFF, 0xFF)
        };

        private static readonly StreakPalette PalEnemyLaser = new StreakPalette
        {
            HaloFade = new Color32(0x6E, 0x0E, 0x1E, 0xA8),
            SheathDark = new Color32(0xDA, 0x1A, 0x26, 0xF0),
            SheathMid = new Color32(0xFF, 0x48, 0x28, 0xFF),
            GlowBright = new Color32(0xFF, 0xAC, 0x44, 0xFF),
            HotCore = new Color32(0xFF, 0xFF, 0xEE, 0xFF),
            LeadTip = new Color32(0xFF, 0xFF, 0xFF, 0xFF)
        };

        private static readonly StreakPalette PalDeflected = new StreakPalette
        {
            HaloFade = new Color32(0x0C, 0x4C, 0x8A, 0x9C),
            SheathDark = new Color32(0x14, 0x88, 0xDC, 0xEC),
            SheathMid = new Color32(0x2A, 0xE4, 0xFF, 0xFF),
            GlowBright = new Color32(0xA4, 0xFA, 0xFF, 0xFF),
            HotCore = new Color32(0xF2, 0xFF, 0xFF, 0xFF),
            LeadTip = new Color32(0xFF, 0xFF, 0xFF, 0xFF)
        };

        [MenuItem("Crow/Sprites/Projectiles/Bake All Bullets (Enemy & Boss)")]
        public static void BakeAllBullets()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[AllBulletsBaker] Stop PlayMode before baking sprites.");
                return;
            }

            Directory.CreateDirectory(BossRigCore.ToAbsolutePath(ProjSheetsDir));
            Directory.CreateDirectory(BossRigCore.ToAbsolutePath(ProjPreviewsDir));

            Color32[][] pistolEnemy = BuildLinearTracerFrames(PalEnemyBallistic, len: 22, halfSheath: 1, hotHeadLen: 7, shimmer: false, beamStyle: false, overdrive: false);
            Color32[][] pistolParry = BuildLinearTracerFrames(PalDeflected, len: 22, halfSheath: 1, hotHeadLen: 7, shimmer: false, beamStyle: false, overdrive: false);

            Color32[][] smgEnemy = BuildLinearTracerFrames(PalEnemyBallistic, len: 33, halfSheath: 1, hotHeadLen: 12, shimmer: true, beamStyle: false, overdrive: false);
            Color32[][] smgParry = BuildLinearTracerFrames(PalDeflected, len: 33, halfSheath: 1, hotHeadLen: 12, shimmer: true, beamStyle: false, overdrive: false);

            Color32[][] laserEnemy = BuildLinearTracerFrames(PalEnemyLaser, len: 40, halfSheath: 2, hotHeadLen: 22, shimmer: true, beamStyle: true, overdrive: false);
            Color32[][] laserParry = BuildLinearTracerFrames(PalDeflected, len: 40, halfSheath: 2, hotHeadLen: 22, shimmer: true, beamStyle: true, overdrive: false);

            Color32[][] berserkEnemy = BuildLinearTracerFrames(PalEnemyLaser, len: 43, halfSheath: 2, hotHeadLen: 26, shimmer: true, beamStyle: true, overdrive: true);
            Color32[][] berserkParry = BuildLinearTracerFrames(PalDeflected, len: 43, halfSheath: 2, hotHeadLen: 26, shimmer: true, beamStyle: true, overdrive: true);

            ExportBulletSheet("Bullet_Pistol", pistolEnemy);
            ExportBulletSheet("Bullet_Pistol_Deflected", pistolParry);

            ExportBulletSheet("Bullet_SMG", smgEnemy);
            ExportBulletSheet("Bullet_SMG_Deflected", smgParry);

            ExportBulletSheet("Bullet_LaserBolt", laserEnemy);
            ExportBulletSheet("Bullet_LaserBolt_Deflected", laserParry);

            ExportBulletSheet("Bullet_BerserkOverdrive", berserkEnemy);
            ExportBulletSheet("Bullet_BerserkOverdrive_Deflected", berserkParry);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{ProjPreviewsDir}/preview_all_bullets_v1.png",
                new[]
                {
                    "1. PISTOL TRACER - ENEMY (F1-F3) / DEFLECTED (F1-F3)",
                    "2. SMG TRACER - ENEMY (F1-F3) / DEFLECTED (F1-F3)",
                    "3. BOSS LASER BOLT - ENEMY (F1-F3) / DEFLECTED (F1-F3)",
                    "4. BOSS BERSERK OVERDRIVE - ENEMY (F1-F3) / DEFLECTED (F1-F3)"
                },
                new[]
                {
                    CombinePairs(pistolEnemy, pistolParry),
                    CombinePairs(smgEnemy, smgParry),
                    CombinePairs(laserEnemy, laserParry),
                    CombinePairs(berserkEnemy, berserkParry)
                },
                scale: 4,
                frameW: CellW,
                frameH: CellH,
                drawRefLines: false);

            AssetDatabase.Refresh();
            Debug.Log("[AllBulletsBaker] Baked all 4 linear flying tracer bullet sheets (48x16, 4f, Center, 64 PPU)! SceneDirty=" + UnityEngine.SceneManagement.SceneManager.GetActiveScene().isDirty);
        }

        private static Color32[][] CombinePairs(Color32[][] enemy, Color32[][] parry)
        {
            return new[] { enemy[0], enemy[1], enemy[2], parry[0], parry[1], parry[2] };
        }

        private static void ExportBulletSheet(string name, Color32[][] frames)
        {
            int count = frames.Length;
            int sheetW = CellW * count;
            Color32[] sheet = new Color32[sheetW * CellH];
            for (int f = 0; f < count; f++)
            {
                BossRigCore.BlitBuffer(frames[f], CellW, CellH, sheet, f * CellW, 0, sheetW);
            }

            string relPath = $"{ProjSheetsDir}/{name}.png";
            BossRigCore.SavePng(sheet, sheetW, CellH, BossRigCore.ToAbsolutePath(relPath));
            BossRigCore.ConfigureSlicedSheet(relPath, name, count, CellW, CellH, SpriteAlignment.Center, 0.5f, 0.5f);
        }

        private static Color32[][] BuildLinearTracerFrames(
            StreakPalette pal,
            int len,
            int halfSheath,
            int hotHeadLen,
            bool shimmer,
            bool beamStyle,
            bool overdrive)
        {
            var frames = new Color32[4][];
            int cy = CellH / 2;
            int startX = Mathf.Max(2, (CellW - len) / 2);
            int tipX = startX + len - 1;

            for (int f = 0; f < 4; f++)
            {
                var buf = new Color32[CellW * CellH];
                int tailTrim = shimmer ? (f % 2) : 0;

                // 1. Tapering linear horizontal streak (+X pointing right)
                for (int x = startX + tailTrim; x <= tipX; x++)
                {
                    float u = (x - startX) / (float)Mathf.Max(1, len - 1); // 0 = rear tail tip, 1 = leading bullet head

                    // Center line (1px razor core + hot bullet head)
                    Color32 cCenter;
                    if (x >= tipX - 2) cCenter = pal.LeadTip;
                    else if (x >= tipX - hotHeadLen) cCenter = pal.HotCore;
                    else if (u > 0.32f) cCenter = pal.GlowBright;
                    else if (u > 0.14f) cCenter = pal.SheathMid;
                    else cCenter = pal.SheathDark;

                    // Subtle high-velocity dash shimmer on far tail
                    if (u < 0.18f && ((x + f) % 3 == 0) && shimmer)
                    {
                        cCenter = pal.HaloFade;
                    }
                    buf[cy * CellW + x] = cCenter;

                    // Upper/lower sheath thickness fades cleanly toward both the rear tail & the sharp needle nose!
                    float needleMask = (x >= tipX - 2) ? (tipX - x) / 3f : 1f;
                    bool drawY1 = (halfSheath >= 1) && (u > (beamStyle ? 0.16f : 0.42f)) && (x < tipX);
                    if (drawY1)
                    {
                        Color32 y1Col;
                        if (overdrive && x >= tipX - hotHeadLen + 4 && x <= tipX - 3)
                            y1Col = pal.HotCore;
                        else if (beamStyle && x >= tipX - hotHeadLen && x <= tipX - 2)
                            y1Col = pal.GlowBright;
                        else if (x >= tipX - 6 && x <= tipX - 1)
                            y1Col = pal.GlowBright;
                        else if (u > 0.55f)
                            y1Col = pal.SheathMid;
                        else
                            y1Col = pal.SheathDark;

                        if (needleMask > 0.35f)
                        {
                            buf[(cy + 1) * CellW + x] = y1Col;
                            buf[(cy - 1) * CellW + x] = y1Col;
                        }
                    }

                    // Tight outer plasma halo (y +/- 2) for Laser / Berserk beams
                    if (halfSheath >= 2 && u > 0.30f && x <= tipX - 4)
                    {
                        Color32 y2Col = (overdrive && x >= tipX - 18 && x <= tipX - 7) ? pal.SheathMid : pal.HaloFade;
                        if (!overdrive && ((x + f) % 4 == 0)) y2Col = pal.HaloFade;
                        buf[(cy + 2) * CellW + x] = y2Col;
                        buf[(cy - 2) * CellW + x] = y2Col;
                    }
                }

                // 2. Subtle high-speed air-tear / muzzle shock glint tight along the streak (no wings!)
                if (beamStyle)
                {
                    int glintX = tipX - 8 - (f * 3) % 10;
                    BossRigCore.SetPixelSafe(buf, CellW, CellH, glintX, cy + 2, pal.GlowBright);
                    BossRigCore.SetPixelSafe(buf, CellW, CellH, glintX, cy - 2, pal.GlowBright);
                }

                if (overdrive)
                {
                    // Overdrive crackling linear micro-streaks parallel to beam
                    int sX = startX + 8 + ((f * 5) % 12);
                    BossRigCore.FillSolidBox(buf, CellW, CellH, sX, cy + 3, sX + 3, cy + 3, pal.SheathMid);
                    BossRigCore.FillSolidBox(buf, CellW, CellH, sX + 4, cy - 3, sX + 7, cy - 3, pal.GlowBright);
                    BossRigCore.SetPixelSafe(buf, CellW, CellH, tipX - 12, cy + 3, pal.HotCore);
                    BossRigCore.SetPixelSafe(buf, CellW, CellH, tipX - 12, cy - 3, pal.HotCore);
                }

                frames[f] = buf;
            }
            return frames;
        }
    }
}
#endif
