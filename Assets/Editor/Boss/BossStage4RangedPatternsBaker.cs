#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor.Boss
{
    /// <summary>
    /// Stage 4 Baker for Boss_SecurityRobot Ranged SMG Patterns:
    /// - HP 6~5 (Shield Folded): Boss_BackjumpSpreadShot (8f, both arms fire spread), Boss_ThreeBurstLaserShot (8f, alternating L/R/L)
    /// - HP 4~2 (Shield Broken): Boss_FailedBackjumpStumble (8f, booster misfire wobble), Boss_OverheatSixBurstAndCool (12f, 6 alternating shots + 1s steam cool)
    /// Outputs synced Body + _Eye sheets for all 4 animations and 2 labeled previews.
    /// </summary>
    public static class BossStage4RangedPatternsBaker
    {
        [MenuItem("Crow/Sprites/Boss/4. Bake Stage 4 (Ranged Patterns)")]
        public static void BakeStage4()
        {
            BossRigCore.BossPartsKit kit = BossRigCore.BuildPartsKit();
            List<string> logs = new List<string>();

            // 1. HP 6~5 Ranged Patterns (Folded Shield)
            BossRigCore.ExportDualAnimationSheets("Boss_BackjumpSpreadShot", kit, BuildBackjumpSpreadPoses(), out var backjump, out string l1);
            BossRigCore.ExportDualAnimationSheets("Boss_ThreeBurstLaserShot", kit, BuildThreeBurstPoses(), out var threeBurst, out string l2);
            logs.Add(l1); logs.Add(l2);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage4_phase1_ranged_v1.png",
                new[]
                {
                    "HP 6~5 BACKJUMP SPREAD SHOT (SHIELD FOLDED - BOTH ARMS FIRE, 8F)",
                    "HP 6~5 THREE BURST LASER SHOT (SHIELD FOLDED - L/R/L ALTERNATING, 8F)"
                },
                new[] { backjump, threeBurst },
                scale: 2);

            // 2. HP 4~2 Ranged Patterns (Broken Shield)
            BossRigCore.ExportDualAnimationSheets("Boss_FailedBackjumpStumble", kit, BuildFailedBackjumpPoses(), out var stumble, out string l3);
            BossRigCore.ExportDualAnimationSheets("Boss_OverheatSixBurstAndCool", kit, BuildOverheatSixBurstPoses(), out var overheat, out string l4);
            logs.Add(l3); logs.Add(l4);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage4_phase2_ranged_v1.png",
                new[]
                {
                    "HP 4~2 FAILED BACKJUMP STUMBLE + PANIC FIRE (NO SHIELD, 8F)",
                    "HP 4~2 OVERHEAT 6-BURST & 1.0S STEAM COOL (NO SHIELD - BOTH ARMS FIRE, 12F)"
                },
                new[] { stumble, overheat },
                scale: 2);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[BossStage4] Ranged SMG Patterns baked cleanly! SceneDirty={SceneManager.GetActiveScene().isDirty}\n" +
                      string.Join("\n", logs));
        }

        private static BossRigCore.BossFramePose[] BuildBackjumpSpreadPoses()
        {
            // HP 6~5 (Folded Shield): 2.5m close trigger -> Booster kicks back 4m -> airborne Both-Arm Spread Shot (-14/0/+14 deg) -> Land
            var frames = new BossRigCore.BossFramePose[8];

            // F1: Squat recoil preparation
            var p0 = BossRigCore.BossFramePose.CreateDefaultRanged("SquatCue");
            p0.BodyDy = -4f; p0.TorsoAngleDeg = -14f; p0.HeadAngleDeg = 12f;
            p0.FrontThighDeg = 32f; p0.FrontKneeBendDeg = -64f;
            p0.BackThighDeg = -18f; p0.BackKneeBendDeg = -46f;
            frames[0] = p0;

            // F2: Dorsal Booster Ignition Kick UP-BACK while aiming twin SMGs downward toward player (+X, -Y)
            var p1 = BossRigCore.BossFramePose.CreateDefaultRanged("BoostKick");
            p1.SnapLowestToZero = false; p1.BodyDy = 5f; p1.BodyDx = -3f;
            p1.TorsoAngleDeg = 8f; p1.HeadAngleDeg = -6f;
            p1.FrontThighDeg = 36f; p1.FrontKneeBendDeg = -58f;
            p1.BackThighDeg = -28f; p1.BackKneeBendDeg = -18f;
            p1.FrontUpperArmDeg = 22f; p1.FrontForearmBendDeg = 46f; // angled downward-forward at grounded player!
            p1.BackUpperArmDeg = 34f; p1.BackForearmBendDeg = 40f;
            p1.BoosterFlame = true; p1.BoosterStrength = 1.35f;
            frames[1] = p1;

            // F3: Air Apex -> BOTH LEFT & RIGHT SMGs FIRE SIMULTANEOUSLY in spread formation!
            var p2 = p1;
            p2.Label = "SpreadBoth";
            p2.BodyDy = 8f; p2.BodyDx = -4f;
            p2.TorsoAngleDeg = 12f; p2.HeadAngleDeg = -9f;
            p2.FrontUpperArmDeg = 18f; p2.FrontForearmBendDeg = 42f;
            p2.BackUpperArmDeg = 30f; p2.BackForearmBendDeg = 38f;
            p2.BackMuzzleFlash = true; p2.FrontMuzzleFlash = true; p2.MuzzleFlashSize = 1.15f;
            p2.BoosterFlame = true; p2.BoosterStrength = 0.85f;
            frames[2] = p2;

            // F4: Air Kickback Recoil
            var p3 = p2;
            p3.Label = "AirRecoil";
            p3.BodyDy = 7f;
            p3.TorsoAngleDeg = 16f; p3.HeadAngleDeg = -12f;
            p3.FrontUpperArmDeg = 26f; p3.FrontForearmBendDeg = 46f;
            p3.BackUpperArmDeg = 38f; p3.BackForearmBendDeg = 42f;
            p3.BackMuzzleFlash = false; p3.FrontMuzzleFlash = false;
            p3.BoosterFlame = false;
            frames[3] = p3;

            // F5: Descent gear extend
            var p4 = BossRigCore.BossFramePose.CreateDefaultRanged("Descend");
            p4.SnapLowestToZero = false; p4.BodyDy = 3f; p4.BodyDx = -2f;
            p4.TorsoAngleDeg = -4f; p4.HeadAngleDeg = 5f;
            p4.FrontThighDeg = 22f; p4.FrontKneeBendDeg = -28f;
            p4.BackThighDeg = -24f; p4.BackKneeBendDeg = -22f;
            frames[4] = p4;

            // F6: Heavy landing crush
            var p5 = BossRigCore.BossFramePose.CreateDefaultRanged("LandCrush");
            p5.BodyDy = -5f; p5.TorsoAngleDeg = -16f; p5.HeadAngleDeg = 13f;
            p5.FrontThighDeg = 34f; p5.FrontKneeBendDeg = -66f;
            p5.BackThighDeg = -24f; p5.BackKneeBendDeg = -48f;
            frames[5] = p5;

            // F7: Stabilize
            var p6 = BossRigCore.BossFramePose.CreateDefaultRanged("Stabilize");
            p6.TorsoAngleDeg = -10f; p6.HeadAngleDeg = 9f;
            frames[6] = p6;

            // F8: R_Ready
            frames[7] = BossRigCore.BossFramePose.CreateDefaultRanged("R_Ready");
            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildThreeBurstPoses()
        {
            // HP 6~5 (Folded Shield): Disciplined Twin-Tier Alternating 3-Burst (Upper Left -> Lower Right -> Upper Left)!
            // Separating Back(Left) upper shoulder tier & Front(Right) lower rib tier makes both guns unmistakably read as 2 distinct barrels!
            var frames = new BossRigCore.BossFramePose[8];

            // F1: Wide Aim + Clear Twin-Tier Separation + Red Laser Telegraph 1
            var p0 = BossRigCore.BossFramePose.CreateDefaultRanged("AimLaser1");
            p0.TorsoAngleDeg = -10f; p0.HeadAngleDeg = 9f;
            p0.BackUpperArmDeg = 54f; p0.BackForearmBendDeg = 46f;   // Upper tier Left SMG
            p0.FrontUpperArmDeg = 12f; p0.FrontForearmBendDeg = 80f; // Lower tier Right SMG
            p0.FrontThighDeg = 18f; p0.FrontKneeBendDeg = -28f;
            p0.BackThighDeg = -20f; p0.BackKneeBendDeg = -20f;
            p0.RangedVfx = BossRigCore.RangedVfxMode.LaserSightRed;
            p0.RangedVfxScale = 0.85f;
            frames[0] = p0;

            // F2: Laser Lock Tightens
            var p1 = p0;
            p1.Label = "AimLaser2";
            p1.BodyDy = -1f; p1.TorsoAngleDeg = -12f; p1.HeadAngleDeg = 11f;
            p1.RangedVfx = BossRigCore.RangedVfxMode.LaserSightRed;
            p1.RangedVfxScale = 1.0f;
            frames[1] = p1;

            // F3: SHOT 1 - UPPER LEFT SMG FIRES! (BackMuzzleFlash high)
            var p2 = p0;
            p2.Label = "Shot1_L";
            p2.RangedVfx = BossRigCore.RangedVfxMode.None;
            p2.BackMuzzleFlash = true; p2.FrontMuzzleFlash = false; p2.MuzzleFlashSize = 1.15f;
            p2.BackUpperArmDeg = 60f; p2.BackForearmBendDeg = 43f; // sharp upward-back kick on Upper Left SMG!
            frames[2] = p2;

            // F4: SHOT 2 - LOWER RIGHT SMG FIRES! (FrontMuzzleFlash low, distinct lower barrel flame!)
            var p3 = p0;
            p3.Label = "Shot2_R";
            p3.RangedVfx = BossRigCore.RangedVfxMode.None;
            p3.BackMuzzleFlash = false; p3.FrontMuzzleFlash = true; p3.MuzzleFlashSize = 1.15f;
            p3.FrontUpperArmDeg = 18f; p3.FrontForearmBendDeg = 76f; // sharp recoil kick on Lower Right SMG!
            frames[3] = p3;

            // F5: SHOT 3 - UPPER LEFT SMG FIRES! (BackMuzzleFlash high)
            var p4 = p0;
            p4.Label = "Shot3_L";
            p4.RangedVfx = BossRigCore.RangedVfxMode.None;
            p4.BackMuzzleFlash = true; p4.FrontMuzzleFlash = false; p4.MuzzleFlashSize = 1.2f;
            p4.BackUpperArmDeg = 61f; p4.BackForearmBendDeg = 42f;
            frames[4] = p4;

            // F6: Recoil absorb
            var p5 = p0;
            p5.Label = "Recoil";
            p5.RangedVfx = BossRigCore.RangedVfxMode.None;
            p5.BodyDy = -1f; p5.TorsoAngleDeg = -6f; p5.HeadAngleDeg = 6f;
            frames[5] = p5;

            // F7: Recover toward standard ready
            var p6 = BossRigCore.BossFramePose.CreateDefaultRanged("Reset");
            p6.TorsoAngleDeg = -9f; p6.HeadAngleDeg = 8f;
            frames[6] = p6;

            // F8: R_Ready
            frames[7] = BossRigCore.BossFramePose.CreateDefaultRanged("R_Ready");
            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildFailedBackjumpPoses()
        {
            // HP 4~2 (Broken Shield): Tries to backjump at <= 2m -> Booster misfires amber sparks + 0.5s stationary wobble!
            var frames = new BossRigCore.BossFramePose[8];

            // F1: Attempts squat
            var p0 = BossRigCore.BossFramePose.CreateDefaultRanged("TryJump");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.BodyDy = -4f; p0.TorsoAngleDeg = -14f; p0.HeadAngleDeg = 11f;
            p0.FrontThighDeg = 30f; p0.FrontKneeBendDeg = -60f;
            p0.BackThighDeg = -18f; p0.BackKneeBendDeg = -44f;
            frames[0] = p0;

            // F2: MISFIRE SPARKS! Dorsal pack pops amber sparks, torso jolts steeply forward
            var p1 = BossRigCore.BossFramePose.CreateDefaultRanged("Misfire");
            p1.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p1.TorsoAngleDeg = -22f; p1.HeadAngleDeg = 16f; p1.BodyDy = -2f;
            p1.FrontUpperArmDeg = 12f; p1.FrontForearmBendDeg = 64f;
            p1.BackUpperArmDeg = 18f; p1.BackForearmBendDeg = 62f;
            p1.FrontHipLiftDy = 3f; p1.FrontThighDeg = 28f; p1.FrontKneeBendDeg = -48f;
            p1.RangedVfx = BossRigCore.RangedVfxMode.BoosterMisfireSparks;
            p1.RangedVfxScale = 1.15f;
            frames[1] = p1;

            // F3: Violent rock backward (+14 deg tilt) fighting imbalance — PANIC-FIRING BOTH SMGs UPWARD-RIGHT!
            var p2 = BossRigCore.BossFramePose.CreateDefaultRanged("TiltBack");
            p2.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = 14f; p2.HeadAngleDeg = -12f; p2.PelvisAngleDeg = 6f;
            p2.BackUpperArmDeg = 56f; p2.BackForearmBendDeg = 42f;
            p2.FrontUpperArmDeg = 32f; p2.FrontForearmBendDeg = 52f;
            p2.BackHipLiftDy = 3f;
            p2.DimEye = true;
            p2.BackMuzzleFlash = true; p2.FrontMuzzleFlash = true; p2.MuzzleFlashSize = 1.0f;
            p2.RangedVfx = BossRigCore.RangedVfxMode.BoosterMisfireSparks;
            p2.RangedVfxScale = 0.90f;
            frames[2] = p2;

            // F4: Lurch forward off-balance (-20 deg tilt) — PANIC-FIRING BOTH SMGs DOWNWARD-RIGHT!
            var p3 = BossRigCore.BossFramePose.CreateDefaultRanged("TiltFwd");
            p3.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p3.TorsoAngleDeg = -22f; p3.HeadAngleDeg = 18f; p3.PelvisAngleDeg = -6f; p3.BodyDy = -3f;
            p3.FrontThighDeg = 32f; p3.FrontKneeBendDeg = -56f;
            p3.FrontUpperArmDeg = 8f; p3.FrontForearmBendDeg = 64f;
            p3.BackUpperArmDeg = 38f; p3.BackForearmBendDeg = 50f;
            p3.BackMuzzleFlash = true; p3.FrontMuzzleFlash = true; p3.MuzzleFlashSize = 1.05f;
            p3.RangedVfx = BossRigCore.RangedVfxMode.BoosterMisfireSparks;
            p3.RangedVfxScale = 0.65f;
            frames[3] = p3;

            // F5: Secondary wobble back — stray Left SMG panic shot!
            var p4 = BossRigCore.BossFramePose.CreateDefaultRanged("WobbleBack");
            p4.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p4.TorsoAngleDeg = 9f; p4.HeadAngleDeg = -7f;
            p4.FrontUpperArmDeg = 28f; p4.FrontForearmBendDeg = 58f;
            p4.BackUpperArmDeg = 48f; p4.BackForearmBendDeg = 48f;
            p4.BackMuzzleFlash = true; p4.FrontMuzzleFlash = false; p4.MuzzleFlashSize = 0.9f;
            p4.DimEye = true;
            frames[4] = p4;

            // F6: Heavy stomp catching weight
            var p5 = BossRigCore.BossFramePose.CreateDefaultRanged("CatchStep");
            p5.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p5.BodyDy = -3f; p5.TorsoAngleDeg = -14f; p5.HeadAngleDeg = 12f;
            p5.FrontThighDeg = 22f; p5.FrontKneeBendDeg = -40f;
            frames[5] = p5;

            // F7: Recover aim
            var p6 = BossRigCore.BossFramePose.CreateDefaultRanged("Recover");
            p6.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p6.TorsoAngleDeg = -10f; p6.HeadAngleDeg = 9f;
            frames[6] = p6;

            // F8: R_NoShield Ready
            var p7 = BossRigCore.BossFramePose.CreateDefaultRanged("R_Ready");
            p7.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            frames[7] = p7;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildOverheatSixBurstPoses()
        {
            // HP 4~2 (Broken Shield): Frantic DUAL-WIELD SIMULTANEOUS BARRAGE!
            // Both Upper-Left & Lower-Right barrels fire TOGETHER across all 6 bursts before exhausting into 1.0s steam cool!
            var frames = new BossRigCore.BossFramePose[12];

            // F1: Wide Braced Overheat Telegraph 1 (Twin separated barrels glowing crimson)
            var p0 = BossRigCore.BossFramePose.CreateDefaultRanged("HeatWarn1");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = -12f; p0.HeadAngleDeg = 10f; p0.BodyDy = -2f;
            p0.BackUpperArmDeg = 54f; p0.BackForearmBendDeg = 46f;   // Upper Left tier
            p0.FrontUpperArmDeg = 12f; p0.FrontForearmBendDeg = 80f; // Lower Right tier
            p0.FrontThighDeg = 24f; p0.FrontKneeBendDeg = -38f;
            p0.BackThighDeg = -24f; p0.BackKneeBendDeg = -26f;
            p0.RangedVfx = BossRigCore.RangedVfxMode.BarrelOverheatGlow;
            p0.RangedVfxScale = 0.85f;
            frames[0] = p0;

            // F2: Max Crimson Overheat Cue
            var p1 = p0;
            p1.Label = "HeatWarn2";
            p1.RangedVfxScale = 1.15f;
            frames[1] = p1;

            // F3..F8: 6-shot Frantic SIMULTANEOUS DUAL-GUN BARRAGE (Both Left & Right roar together!)
            float[] jitterFront = { 2f, 7f, -2f, 5f, 8f, 3f };
            float[] jitterBack = { 5f, -1f, 6f, 2f, -2f, 7f };
            for (int shot = 0; shot < 6; shot++)
            {
                var ps = p0;
                ps.Label = $"Dual{shot + 1}";
                ps.TorsoAngleDeg = -10f + (shot % 2 == 0 ? 3f : -2f);
                ps.BackMuzzleFlash = true;
                ps.FrontMuzzleFlash = true;
                ps.MuzzleFlashSize = shot >= 4 ? 1.15f : 0.98f;
                ps.FrontUpperArmDeg = 12f + jitterFront[shot];
                ps.FrontForearmBendDeg = 80f - jitterFront[shot] * 0.4f;
                ps.BackUpperArmDeg = 54f + jitterBack[shot];
                ps.BackForearmBendDeg = 46f - jitterBack[shot] * 0.4f;
                ps.RangedVfx = BossRigCore.RangedVfxMode.BarrelOverheatGlow;
                ps.RangedVfxScale = 1.1f;
                frames[2 + shot] = ps;
            }

            // F9-F11: FORCED COOLING (1.0s Vulnerable Window!) — Sagging SMGs, Hunched Torso, Dim Visor, White Steam Puffs!
            var pc0 = BossRigCore.BossFramePose.CreateDefaultRanged("CoolSteam1");
            pc0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            pc0.BodyDy = -4f; pc0.TorsoAngleDeg = -18f; pc0.HeadAngleDeg = 14f;
            pc0.FrontThighDeg = 20f; pc0.FrontKneeBendDeg = -40f;
            pc0.BackThighDeg = -20f; pc0.BackKneeBendDeg = -32f;
            pc0.FrontUpperArmDeg = -4f; pc0.FrontForearmBendDeg = 54f; // exhausted sagging guns
            pc0.BackUpperArmDeg = 6f; pc0.BackForearmBendDeg = 50f;
            pc0.DimEye = true;
            pc0.RangedVfx = BossRigCore.RangedVfxMode.BarrelSteamCool;
            pc0.RangedVfxScale = 1.1f;
            frames[8] = pc0;

            var pc1 = pc0;
            pc1.Label = "CoolSteam2";
            pc1.BodyDy = -5f; pc1.TorsoAngleDeg = -20f;
            pc1.RangedVfxOffset = new Vector2(-1f, 3f);
            pc1.RangedVfxScale = 1.25f;
            frames[9] = pc1;

            var pc2 = pc0;
            pc2.Label = "CoolSteam3";
            pc2.BodyDy = -4f; pc2.TorsoAngleDeg = -16f;
            pc2.DimEye = false; // eyes flicker back online near end of cool
            pc2.RangedVfxOffset = new Vector2(1f, 2f);
            pc2.RangedVfxScale = 0.85f;
            frames[10] = pc2;

            // F12: R_NoShield Ready
            var pEnd = BossRigCore.BossFramePose.CreateDefaultRanged("R_Ready");
            pEnd.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            frames[11] = pEnd;

            return frames;
        }
    }
}
#endif
