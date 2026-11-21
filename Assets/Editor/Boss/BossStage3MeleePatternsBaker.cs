#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor.Boss
{
    /// <summary>
    /// Stage 3 Baker for Boss_SecurityRobot Melee Patterns (HP 6~5 WithShield & HP 4~2 NoShield + Shoulder Tackle):
    /// - HP 6~5: Boss_ShieldChargeAndSlam (10f), Boss_ShieldPush (6f), Boss_BatonSwing (7f, Clash-ready)
    /// - Broken Fallback: Boss_ShoulderTackleCharge (10f), Boss_ShoulderTacklePush (6f)
    /// - HP 4~2: Boss_DoubleHorizontalSlash (10f), Boss_GroundSlamShockwave (9f)
    /// Outputs synced Body + _Eye sheets for all 7 animations and 3 labeled previews.
    /// </summary>
    public static class BossStage3MeleePatternsBaker
    {
        [MenuItem("Crow/Sprites/Boss/3. Bake Stage 3 (Melee Patterns)")]
        public static void BakeStage3()
        {
            BossRigCore.BossPartsKit kit = BossRigCore.BuildPartsKit();
            List<string> logs = new List<string>();

            // 1. Phase 1 Shielded Melee Patterns
            BossRigCore.ExportDualAnimationSheets("Boss_ShieldChargeAndSlam", kit, BuildChargeAndSlamPoses(withShield: true), out var chargeShield, out string l1);
            BossRigCore.ExportDualAnimationSheets("Boss_ShieldPush", kit, BuildPushPoses(withShield: true), out var pushShield, out string l2);
            BossRigCore.ExportDualAnimationSheets("Boss_BatonSwing", kit, BuildBatonSwingPoses(), out var batonSwing, out string l3);
            logs.Add(l1); logs.Add(l2); logs.Add(l3);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage3_shield_melee_v1.png",
                new[]
                {
                    "HP 6~5 SHIELD CHARGE & FLOOR SLAM (10F)",
                    "HP 6~5 SHIELD PUSH KNOCKBACK (6F)",
                    "HP 6~5 BATON SWING - CLASH ENABLED (7F)"
                },
                new[] { chargeShield, pushShield, batonSwing },
                scale: 2);

            // 2. Shoulder Tackle Variants (No Shield)
            BossRigCore.ExportDualAnimationSheets("Boss_ShoulderTackleCharge", kit, BuildChargeAndSlamPoses(withShield: false), out var chargeTackle, out string l4);
            BossRigCore.ExportDualAnimationSheets("Boss_ShoulderTacklePush", kit, BuildPushPoses(withShield: false), out var pushTackle, out string l5);
            logs.Add(l4); logs.Add(l5);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage3_tackle_melee_v1.png",
                new[]
                {
                    "SHOULDER TACKLE CHARGE & SLAM (NO SHIELD, 10F)",
                    "SHOULDER TACKLE PUSH (NO SHIELD, 6F)"
                },
                new[] { chargeTackle, pushTackle },
                scale: 2);

            // 3. Phase 2 Broken-Shield Melee Patterns (HP 4~2)
            BossRigCore.ExportDualAnimationSheets("Boss_DoubleHorizontalSlash", kit, BuildDoubleSlashPoses(), out var doubleSlash, out string l6);
            BossRigCore.ExportDualAnimationSheets("Boss_GroundSlamShockwave", kit, BuildGroundSlamPoses(), out var groundSlam, out string l7);
            logs.Add(l6); logs.Add(l7);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage3_phase2_melee_v1.png",
                new[]
                {
                    "HP 4~2 DOUBLE HORIZONTAL SLASH + UPPERCUT (NO SHIELD, 10F)",
                    "HP 4~2 GROUND SLAM SHOCKWAVE (NO SHIELD, 9F)"
                },
                new[] { doubleSlash, groundSlam },
                scale: 2);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[BossStage3] Melee Combat Patterns baked cleanly! SceneDirty={SceneManager.GetActiveScene().isDirty}\n" +
                      string.Join("\n", logs));
        }

        private static BossRigCore.BossFramePose[] BuildChargeAndSlamPoses(bool withShield)
        {
            // Strict shoulder joint integrity (-60..+80 deg UpperArm):
            // F1-F2: Deep brace | F3-F4: Wedge Ram Drive (+ground dust streaks) |
            // F5-F6: Skid & Elbow-Bent Overhead Windup (pauldron stays upright!) |
            // F7-F8: Forward Baton Floor Smash CLEAR AHEAD of pulled-back shield! | F9-F10: Recover
            var frames = new BossRigCore.BossFramePose[10];

            // F1: Deep coiled anticipation
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Brace1");
            p0.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = 8f; p0.HeadAngleDeg = -6f; p0.BodyDy = -3f;
            p0.FrontThighDeg = 28f; p0.FrontKneeBendDeg = -52f;
            p0.BackThighDeg = -22f; p0.BackKneeBendDeg = -32f;
            p0.FrontUpperArmDeg = withShield ? -42f : 18f;
            p0.FrontForearmBendDeg = withShield ? 22f : 82f; // shoulder tackle tucks arm across chest
            p0.BatonRelativeAngleDeg = withShield ? -144f : -138f;
            p0.BackUpperArmDeg = withShield ? -6f : 24f; p0.BackForearmBendDeg = withShield ? 72f : 66f;
            p0.ShieldOffset = new Vector2(-5f, -3f); p0.ShieldAngleDeg = 5f;
            frames[0] = p0;

            // F2: Lean into battering ram + booster ignition
            var p1 = p0;
            p1.Label = "Brace2";
            p1.TorsoAngleDeg = -18f; p1.HeadAngleDeg = 14f; p1.BodyDy = -4f;
            p1.FrontThighDeg = 22f; p1.FrontKneeBendDeg = -48f;
            p1.BackThighDeg = -34f; p1.BackKneeBendDeg = -22f;
            p1.FrontUpperArmDeg = withShield ? -46f : 26f;
            p1.FrontForearmBendDeg = withShield ? 20f : 86f;
            p1.BackUpperArmDeg = withShield ? 16f : 34f; p1.BackForearmBendDeg = withShield ? 78f : 62f;
            p1.ShieldOffset = new Vector2(1f, -2f); p1.ShieldAngleDeg = -4f;
            p1.BoosterFlame = true; p1.BoosterStrength = 0.65f;
            frames[1] = p1;

            // F3: Charge Ram 1 (Shield wedged ahead OR heavy shoulder prow ram!)
            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("RamDrive1");
            p2.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = -22f; p2.HeadAngleDeg = 16f; p2.BodyDy = -3f;
            p2.FrontThighDeg = 38f; p2.FrontKneeBendDeg = -54f;
            p2.BackThighDeg = -40f; p2.BackKneeBendDeg = -18f;
            p2.FrontUpperArmDeg = withShield ? -48f : 28f;
            p2.FrontForearmBendDeg = withShield ? 18f : 86f;
            p2.BatonRelativeAngleDeg = withShield ? -150f : -144f;
            p2.BackUpperArmDeg = withShield ? 26f : -28f; p2.BackForearmBendDeg = withShield ? 76f : 52f;
            p2.ShieldOffset = new Vector2(7f, -1f); p2.ShieldAngleDeg = -6f;
            p2.BoosterFlame = true; p2.BoosterStrength = 1.25f;
            p2.MeleeVfx = BossRigCore.MeleeVfxMode.ChargeSpeedStreak;
            frames[2] = p2;

            // F4: Charge Ram 2 (opposite heavy drive stride)
            var p3 = p2;
            p3.Label = "RamDrive2";
            p3.FrontThighDeg = -30f; p3.FrontKneeBendDeg = -28f;
            p3.BackThighDeg = 36f; p3.BackKneeBendDeg = -46f;
            p3.BodyDy = -2f;
            p3.BoosterFlame = true; p3.BoosterStrength = 1.35f;
            p3.MeleeVfx = BossRigCore.MeleeVfxMode.ChargeSpeedStreak;
            frames[3] = p3;

            // F5: Skid Brake & Elbow-Bent Overhead Baton Windup (Shield stays cleanly out in forward guard!)
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("SkidWind");
            p4.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p4.TorsoAngleDeg = 6f; p4.HeadAngleDeg = -5f; p4.BodyDy = -2f;
            p4.FrontThighDeg = 34f; p4.FrontKneeBendDeg = -42f;
            p4.BackThighDeg = -24f; p4.BackKneeBendDeg = -34f;
            p4.FrontUpperArmDeg = 58f; p4.FrontForearmBendDeg = 54f; p4.BatonRelativeAngleDeg = -104f;
            p4.BackUpperArmDeg = withShield ? 2f : -14f; p4.BackForearmBendDeg = withShield ? 76f : 68f;
            p4.ShieldOffset = new Vector2(-2f, -1f); p4.ShieldAngleDeg = 2f;
            frames[4] = p4;

            // F6: Peak Coiled Windup
            var p5 = p4;
            p5.Label = "WindPeak";
            p5.TorsoAngleDeg = 10f; p5.HeadAngleDeg = -8f;
            p5.FrontUpperArmDeg = 68f; p5.FrontForearmBendDeg = 52f; p5.BatonRelativeAngleDeg = -98f;
            frames[5] = p5;

            // F7: Heavy Floor Baton Slam (Shield stays braced steadily ahead of chest while Baton arm swings in front!)
            var p6 = BossRigCore.BossFramePose.CreateDefaultMelee("FloorSlam");
            p6.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p6.TorsoAngleDeg = -22f; p6.HeadAngleDeg = 16f; p6.BodyDy = -6f;
            p6.FrontThighDeg = 32f; p6.FrontKneeBendDeg = -62f;
            p6.BackThighDeg = -32f; p6.BackKneeBendDeg = -44f;
            p6.FrontUpperArmDeg = 64f; p6.FrontForearmBendDeg = -12f; p6.BatonRelativeAngleDeg = -150f;
            p6.BackUpperArmDeg = withShield ? 4f : -22f; p6.BackForearmBendDeg = withShield ? 76f : 68f;
            p6.ShieldOffset = new Vector2(-1f, -2f); p6.ShieldAngleDeg = -2f;
            p6.MeleeVfx = BossRigCore.MeleeVfxMode.FloorSlamGoldSpark;
            p6.MeleeVfxOffset = new Vector2(0f, 0f);
            p6.MeleeVfxScale = 1.15f;
            frames[6] = p6;

            // F8: Smash Follow-through embedded into floor
            var p7 = p6;
            p7.Label = "SlamHold";
            p7.BodyDy = -7f;
            p7.MeleeVfx = BossRigCore.MeleeVfxMode.FloorSlamGoldSpark;
            p7.MeleeVfxScale = 0.78f;
            frames[7] = p7;

            // F9: Heavy hydraulic pull-up
            var p8 = BossRigCore.BossFramePose.CreateDefaultMelee("PullUp");
            p8.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p8.TorsoAngleDeg = -14f; p8.HeadAngleDeg = 11f; p8.BodyDy = -2f;
            p8.FrontThighDeg = 22f; p8.FrontKneeBendDeg = -40f;
            p8.BackThighDeg = -20f; p8.BackKneeBendDeg = -30f;
            p8.FrontUpperArmDeg = 14f; p8.FrontForearmBendDeg = 28f; p8.BatonRelativeAngleDeg = -124f;
            p8.BackUpperArmDeg = withShield ? 5f : -8f; p8.BackForearmBendDeg = withShield ? 77f : 72f;
            p8.ShieldOffset = new Vector2(-1f, -2f);
            frames[8] = p8;

            // F10: Melee Ready
            var p9 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p9.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p9.BackUpperArmDeg = withShield ? 6f : -6f;
            p9.BackForearmBendDeg = withShield ? 78f : 68f;
            frames[9] = p9;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildPushPoses(bool withShield)
        {
            // Keep ShieldPush 100% crisp as approved; ShoulderTacklePush (withShield=false) leads with tucked armored shoulder!
            var frames = new BossRigCore.BossFramePose[6];

            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("CoilBack");
            p0.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = 12f; p0.HeadAngleDeg = -9f; p0.BodyDy = -2f;
            p0.FrontThighDeg = 22f; p0.FrontKneeBendDeg = -42f;
            p0.BackThighDeg = -18f; p0.BackKneeBendDeg = -28f;
            p0.FrontUpperArmDeg = withShield ? -42f : 16f;
            p0.FrontForearmBendDeg = withShield ? 20f : 80f;
            p0.BatonRelativeAngleDeg = -146f;
            p0.BackUpperArmDeg = withShield ? -16f : 8f; p0.BackForearmBendDeg = withShield ? 72f : 62f;
            p0.ShieldOffset = new Vector2(-6f, -2f); p0.ShieldAngleDeg = 8f;
            frames[0] = p0;

            var p1 = p0;
            p1.Label = "PreCue";
            p1.TorsoAngleDeg = 15f; p1.BodyDy = -3f;
            p1.ShieldOffset = new Vector2(-7f, -2f); p1.ShieldAngleDeg = 10f;
            frames[1] = p1;

            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("BashOut");
            p2.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = withShield ? -22f : -26f; p2.HeadAngleDeg = withShield ? 16f : 18f; p2.BodyDy = -2f;
            p2.FrontThighDeg = 34f; p2.FrontKneeBendDeg = -48f;
            p2.BackThighDeg = -34f; p2.BackKneeBendDeg = -16f;
            p2.FrontUpperArmDeg = withShield ? -48f : 28f;
            p2.FrontForearmBendDeg = withShield ? 18f : 86f;
            p2.BatonRelativeAngleDeg = -152f;
            p2.BackUpperArmDeg = withShield ? 42f : -26f; p2.BackForearmBendDeg = withShield ? 48f : 56f;
            p2.ShieldOffset = new Vector2(11f, 0f); p2.ShieldAngleDeg = -8f;
            p2.MeleeVfx = withShield ? BossRigCore.MeleeVfxMode.ShieldBashWave : BossRigCore.MeleeVfxMode.ShoulderRamShock;
            p2.MeleeVfxScale = 1.15f;
            frames[2] = p2;

            var p3 = p2;
            p3.Label = "BashHold";
            p3.ShieldOffset = new Vector2(10f, -1f);
            p3.MeleeVfxScale = 0.80f;
            frames[3] = p3;

            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("Recoil");
            p4.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p4.TorsoAngleDeg = -11f; p4.HeadAngleDeg = 9f;
            p4.FrontUpperArmDeg = -26f; p4.FrontForearmBendDeg = 30f; p4.BatonRelativeAngleDeg = -132f;
            p4.BackUpperArmDeg = withShield ? 14f : 4f; p4.BackForearmBendDeg = withShield ? 72f : 66f;
            p4.ShieldOffset = new Vector2(2f, -2f); p4.ShieldAngleDeg = -3f;
            frames[4] = p4;

            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p5.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p5.BackUpperArmDeg = withShield ? 6f : -6f;
            p5.BackForearmBendDeg = withShield ? 78f : 68f;
            frames[5] = p5;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildBatonSwingPoses()
        {
            // Intact shoulder joint (UpperArm <= 74 deg!) + Clear Forward Extension past parted Shield + Attached Cyan Swing Trail!
            var frames = new BossRigCore.BossFramePose[7];

            // F1: Pull elbow forward-chest & bend forearm up into clean visor-level high guard (Shield stays steady forward!)
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Windup1");
            p0.TorsoAngleDeg = 8f; p0.HeadAngleDeg = -6f; p0.BodyDy = -1f;
            p0.FrontUpperArmDeg = 52f; p0.FrontForearmBendDeg = 60f; p0.BatonRelativeAngleDeg = -96f;
            p0.BackUpperArmDeg = 2f; p0.BackForearmBendDeg = 78f;
            p0.ShieldOffset = new Vector2(-2f, -1f); p0.ShieldAngleDeg = 1f;
            frames[0] = p0;

            // F2: High peak coil
            var p1 = p0;
            p1.Label = "PeakCoil";
            p1.TorsoAngleDeg = 12f; p1.HeadAngleDeg = -9f; p1.BodyDy = -2f;
            p1.FrontUpperArmDeg = 62f; p1.FrontForearmBendDeg = 58f; p1.BatonRelativeAngleDeg = -90f;
            p1.BackUpperArmDeg = 1f; p1.BackForearmBendDeg = 78f;
            p1.ShieldOffset = new Vector2(-2f, -1f); p1.ShieldAngleDeg = 2f;
            frames[1] = p1;

            // F3: SNAP Cleave Down-Forward (Near Baton Arm swings IN FRONT while Shield holds steady forward guard!)
            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("Cleave1");
            p2.TorsoAngleDeg = -18f; p2.HeadAngleDeg = 14f; p2.BodyDy = -3f;
            p2.FrontThighDeg = 30f; p2.FrontKneeBendDeg = -48f;
            p2.BackThighDeg = -28f; p2.BackKneeBendDeg = -24f;
            p2.FrontUpperArmDeg = 74f; p2.FrontForearmBendDeg = 12f; p2.BatonRelativeAngleDeg = -126f;
            p2.BackUpperArmDeg = 2f; p2.BackForearmBendDeg = 76f;
            p2.ShieldOffset = new Vector2(-2f, -2f); p2.ShieldAngleDeg = -1f;
            p2.MeleeVfx = BossRigCore.MeleeVfxMode.BatonCleaveCyan;
            p2.MeleeVfxScale = 1.1f;
            frames[2] = p2;

            // F4: Extended forward follow-through (active MeleeHitbox still live!)
            var p3 = p2;
            p3.Label = "Cleave2";
            p3.TorsoAngleDeg = -21f; p3.HeadAngleDeg = 15f;
            p3.FrontUpperArmDeg = 46f; p3.FrontForearmBendDeg = 6f; p3.BatonRelativeAngleDeg = -124f;
            p3.MeleeVfx = BossRigCore.MeleeVfxMode.BatonCleaveCyan;
            p3.MeleeVfxScale = 0.85f;
            frames[3] = p3;

            // F5: End swing deceleration
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("Follow");
            p4.TorsoAngleDeg = -16f; p4.HeadAngleDeg = 13f;
            p4.FrontUpperArmDeg = 12f; p4.FrontForearmBendDeg = 22f; p4.BatonRelativeAngleDeg = -124f;
            p4.BackUpperArmDeg = 4f; p4.BackForearmBendDeg = 78f;
            p4.ShieldOffset = new Vector2(-1f, -2f);
            frames[4] = p4;

            // F6: Guard recover
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("Recover");
            p5.TorsoAngleDeg = -10f; p5.HeadAngleDeg = 9f;
            p5.FrontUpperArmDeg = -10f; p5.FrontForearmBendDeg = 32f; p5.BatonRelativeAngleDeg = -122f;
            p5.BackUpperArmDeg = 5f; p5.BackForearmBendDeg = 78f;
            p5.ShieldOffset = new Vector2(-1f, -2f);
            frames[5] = p5;

            // F7: M_Ready
            frames[6] = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildDoubleSlashPoses()
        {
            // Dynamic Two-Hit Chain (HP 4~2 NoShield) with intact shoulder joints & attached blade smear wedges!
            var frames = new BossRigCore.BossFramePose[10];

            // F1: Coiled low backhand windup
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Windup");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = -14f; p0.HeadAngleDeg = 10f; p0.BodyDy = -3f;
            p0.FrontThighDeg = 28f; p0.FrontKneeBendDeg = -52f;
            p0.BackThighDeg = -22f; p0.BackKneeBendDeg = -30f;
            p0.FrontUpperArmDeg = -52f; p0.FrontForearmBendDeg = 18f; p0.BatonRelativeAngleDeg = -114f;
            p0.BackUpperArmDeg = 32f; p0.BackForearmBendDeg = 58f;
            frames[0] = p0;

            // F2: Max Back-twist Tension
            var p1 = p0;
            p1.Label = "PeakWind";
            p1.TorsoAngleDeg = -18f; p1.BodyDy = -4f;
            p1.FrontUpperArmDeg = -58f; p1.FrontForearmBendDeg = 20f; p1.BatonRelativeAngleDeg = -110f;
            frames[1] = p1;

            // F3: HIT 1 - Extended Horizontal Step Forehand Sweep + Attached Orange Blade Wedge!
            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("Slash1");
            p2.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = -20f; p2.HeadAngleDeg = 15f; p2.BodyDy = -3f;
            p2.FrontThighDeg = 36f; p2.FrontKneeBendDeg = -50f;
            p2.BackThighDeg = -34f; p2.BackKneeBendDeg = -20f;
            p2.FrontUpperArmDeg = 68f; p2.FrontForearmBendDeg = 12f; p2.BatonRelativeAngleDeg = -144f;
            p2.BackUpperArmDeg = -34f; p2.BackForearmBendDeg = 40f;
            p2.MeleeVfx = BossRigCore.MeleeVfxMode.SlashSweepOrange;
            p2.MeleeVfxScale = 1.15f;
            frames[2] = p2;

            // F4: Hit 1 Whip Extended Finish
            var p3 = p2;
            p3.Label = "Slash1End";
            p3.FrontUpperArmDeg = 76f; p3.FrontForearmBendDeg = 8f; p3.BatonRelativeAngleDeg = -132f;
            p3.MeleeVfxScale = 0.85f;
            frames[3] = p3;

            // F5: 0.11s Low Chain Pivot (Arm drops down-forward loading rising Uppercut!)
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("Rechamber");
            p4.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p4.TorsoAngleDeg = -18f; p4.HeadAngleDeg = 14f; p4.BodyDy = -5f;
            p4.FrontThighDeg = 28f; p4.FrontKneeBendDeg = -58f;
            p4.BackThighDeg = -28f; p4.BackKneeBendDeg = -36f;
            p4.FrontUpperArmDeg = 10f; p4.FrontForearmBendDeg = 26f; p4.BatonRelativeAngleDeg = -146f;
            p4.BackUpperArmDeg = -16f; p4.BackForearmBendDeg = 60f;
            frames[4] = p4;

            // F6: HIT 2 - Advancing Rising Uppercut (Shoulder <= 78 deg, elbow drives UP-FORWARD!) + Attached Amber Wedge!
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("Uppercut1");
            p5.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p5.TorsoAngleDeg = 6f; p5.HeadAngleDeg = -5f; p5.BodyDy = 1f;
            p5.FrontThighDeg = 32f; p5.FrontKneeBendDeg = -36f;
            p5.BackThighDeg = -32f; p5.BackKneeBendDeg = -20f;
            p5.FrontUpperArmDeg = 78f; p5.FrontForearmBendDeg = 24f; p5.BatonRelativeAngleDeg = -124f;
            p5.BackUpperArmDeg = -32f; p5.BackForearmBendDeg = 44f;
            p5.MeleeVfx = BossRigCore.MeleeVfxMode.SlashUppercutAmber;
            p5.MeleeVfxScale = 1.2f;
            frames[5] = p5;

            // F7: Uppercut High Follow-through (arm bent upright cleanly without shoulder dislocation)
            var p6 = p5;
            p6.Label = "Uppercut2";
            p6.TorsoAngleDeg = 10f; p6.HeadAngleDeg = -8f;
            p6.FrontUpperArmDeg = 74f; p6.FrontForearmBendDeg = 40f; p6.BatonRelativeAngleDeg = -124f;
            p6.MeleeVfxScale = 0.88f;
            frames[6] = p6;

            // F8: Post-uppercut settle
            var p7 = BossRigCore.BossFramePose.CreateDefaultMelee("FollowDown");
            p7.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p7.TorsoAngleDeg = -8f; p7.HeadAngleDeg = 7f; p7.BodyDy = -2f;
            p7.FrontUpperArmDeg = 42f; p7.FrontForearmBendDeg = 34f; p7.BatonRelativeAngleDeg = -116f;
            p7.BackUpperArmDeg = -12f; p7.BackForearmBendDeg = 66f;
            frames[7] = p7;

            // F9: Heavy settle
            var p8 = BossRigCore.BossFramePose.CreateDefaultMelee("Recover");
            p8.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p8.TorsoAngleDeg = -10f; p8.HeadAngleDeg = 8f;
            p8.FrontUpperArmDeg = -8f; p8.FrontForearmBendDeg = 36f; p8.BatonRelativeAngleDeg = -120f;
            p8.BackUpperArmDeg = -8f; p8.BackForearmBendDeg = 68f;
            frames[8] = p8;

            // F10: M_NoShield Ready
            var p9 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p9.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p9.BackUpperArmDeg = -6f; p9.BackForearmBendDeg = 68f;
            frames[9] = p9;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildGroundSlamPoses()
        {
            // HP 4~2 NoShield: Clean intact shoulders (<= 74 deg, forearms bent sharply overhead) -> Heavy Two-Arm Ground Smash!
            var frames = new BossRigCore.BossFramePose[9];

            // F1: Squat
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Squat");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.BodyDy = -6f; p0.TorsoAngleDeg = -16f; p0.HeadAngleDeg = 12f;
            p0.FrontThighDeg = 38f; p0.FrontKneeBendDeg = -74f;
            p0.BackThighDeg = -20f; p0.BackKneeBendDeg = -58f;
            p0.FrontUpperArmDeg = -32f; p0.FrontForearmBendDeg = 30f; p0.BatonRelativeAngleDeg = -132f;
            p0.BackUpperArmDeg = -22f; p0.BackForearmBendDeg = 52f;
            frames[0] = p0;

            // F2: Vertical Hop Launch (Shoulders forward +70, forearms lifting up overhead cleanly)
            var p1 = BossRigCore.BossFramePose.CreateDefaultMelee("Launch");
            p1.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p1.SnapLowestToZero = false; p1.BodyDy = 5f;
            p1.TorsoAngleDeg = 4f; p1.HeadAngleDeg = -4f;
            p1.FrontThighDeg = 18f; p1.FrontKneeBendDeg = -22f;
            p1.BackThighDeg = -14f; p1.BackKneeBendDeg = -18f;
            p1.FrontUpperArmDeg = 68f; p1.FrontForearmBendDeg = 46f; p1.BatonRelativeAngleDeg = -104f;
            p1.BackUpperArmDeg = 64f; p1.BackForearmBendDeg = 48f;
            p1.BoosterFlame = true; p1.BoosterStrength = 1.25f;
            frames[1] = p1;

            // F3: Apex High (Both forearms cocked overhead, pauldrons cleanly seated!)
            var p2 = p1;
            p2.Label = "Apex";
            p2.BodyDy = 7f; p2.TorsoAngleDeg = 10f; p2.HeadAngleDeg = -8f;
            p2.FrontThighDeg = 36f; p2.FrontKneeBendDeg = -70f;
            p2.BackThighDeg = -12f; p2.BackKneeBendDeg = -64f;
            p2.FrontUpperArmDeg = 72f; p2.FrontForearmBendDeg = 58f; p2.BatonRelativeAngleDeg = -96f;
            p2.BackUpperArmDeg = 68f; p2.BackForearmBendDeg = 60f;
            p2.BoosterStrength = 0.7f;
            frames[2] = p2;

            // F4: Hang Coiled Pre-Plunge
            var p3 = p2;
            p3.Label = "HangCoil";
            p3.BodyDy = 6f; p3.TorsoAngleDeg = 12f;
            p3.BoosterFlame = false;
            frames[3] = p3;

            // F5: High-Speed Plunge (-22 m/s drop)
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("Plunge");
            p4.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p4.SnapLowestToZero = false; p4.BodyDy = 3f;
            p4.TorsoAngleDeg = -18f; p4.HeadAngleDeg = 14f;
            p4.FrontThighDeg = 24f; p4.FrontKneeBendDeg = -34f;
            p4.BackThighDeg = -20f; p4.BackKneeBendDeg = -28f;
            p4.FrontUpperArmDeg = 72f; p4.FrontForearmBendDeg = 24f; p4.BatonRelativeAngleDeg = -114f;
            p4.BackUpperArmDeg = 68f; p4.BackForearmBendDeg = 28f;
            p4.BoosterFlame = true; p4.BoosterStrength = 1.3f;
            frames[4] = p4;

            // F6: EARTH-SHATTER IMPACT - BOTH Arms Drive Down Into Ground + Twin Cyan Shockwaves!
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("Impact");
            p5.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p5.BodyDy = -8f; p5.TorsoAngleDeg = -24f; p5.HeadAngleDeg = 18f;
            p5.FrontThighDeg = 42f; p5.FrontKneeBendDeg = -82f;
            p5.BackThighDeg = -22f; p5.BackKneeBendDeg = -66f;
            p5.FrontUpperArmDeg = 54f; p5.FrontForearmBendDeg = -8f; p5.BatonRelativeAngleDeg = -160f;
            p5.BackUpperArmDeg = 56f; p5.BackForearmBendDeg = -4f;
            p5.MeleeVfx = BossRigCore.MeleeVfxMode.GroundShockwaveTwin;
            p5.MeleeVfxOffset = new Vector2(0f, 3f);
            p5.MeleeVfxScale = 1.15f;
            frames[5] = p5;

            // F7: Shockwave Expansion Hold
            var p6 = p5;
            p6.Label = "WaveOut";
            p6.BodyDy = -7f;
            p6.MeleeVfx = BossRigCore.MeleeVfxMode.GroundShockwaveTwin;
            p6.MeleeVfxOffset = new Vector2(0f, 3f);
            p6.MeleeVfxScale = 0.85f;
            frames[6] = p6;

            // F8: Hydraulic Rise
            var p7 = BossRigCore.BossFramePose.CreateDefaultMelee("Rise");
            p7.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p7.BodyDy = -3f; p7.TorsoAngleDeg = -14f; p7.HeadAngleDeg = 10f;
            p7.FrontThighDeg = 26f; p7.FrontKneeBendDeg = -46f;
            p7.BackThighDeg = -18f; p7.BackKneeBendDeg = -34f;
            p7.FrontUpperArmDeg = 2f; p7.FrontForearmBendDeg = 28f; p7.BatonRelativeAngleDeg = -114f;
            p7.BackUpperArmDeg = 4f; p7.BackForearmBendDeg = 56f;
            frames[7] = p7;

            // F9: M_NoShield Ready
            var p8 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p8.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p8.BackUpperArmDeg = -6f; p8.BackForearmBendDeg = 68f;
            frames[8] = p8;

            return frames;
        }
    }
}
#endif
