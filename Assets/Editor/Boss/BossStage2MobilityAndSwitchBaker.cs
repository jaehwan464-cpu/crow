#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor.Boss
{
    /// <summary>
    /// Stage 2 Baker for Boss_SecurityRobot:
    /// - StanceSwitch (6f each): ToRanged (Shield Open -> Folded + Baton Holstered -> Dual SMG Deploy)
    ///   & ToMelee (Dual SMG Retract -> Unfold Shield + Draw Baton), plus NoShield broken variants
    /// - VerticalLeap / Jump (5f each): Crouch -> Booster Ignition -> Ascent -> Apex -> Land Crush
    /// - DownwardSlam / Fall (4f each): Drop Brace -> High-Speed Plunge -> Shatter Land -> Recover
    /// Outputs synced Body + _Eye sheets for all 12 animations and 3 labeled previews.
    /// </summary>
    public static class BossStage2MobilityAndSwitchBaker
    {
        [MenuItem("Crow/Sprites/Boss/2. Bake Stage 2 (StanceSwitch, VerticalLeap, DownwardSlam)")]
        public static void BakeStage2()
        {
            BossRigCore.BossPartsKit kit = BossRigCore.BuildPartsKit();
            List<string> logs = new List<string>();

            // 1. Stance Switch animations (Melee <-> Ranged, WithShield & BrokenShield)
            BossRigCore.ExportDualAnimationSheets("Boss_Switch_ToRanged", kit, BuildToRangedPoses(true), out var swToRangedOpen, out string l1);
            BossRigCore.ExportDualAnimationSheets("Boss_Switch_NoShield_ToRanged", kit, BuildToRangedPoses(false), out var swToRangedBroken, out string l2);
            BossRigCore.ExportDualAnimationSheets("Boss_Switch_ToMelee", kit, BuildToMeleePoses(true), out var swToMeleeOpen, out string l3);
            BossRigCore.ExportDualAnimationSheets("Boss_Switch_NoShield_ToMelee", kit, BuildToMeleePoses(false), out var swToMeleeBroken, out string l4);
            logs.Add(l1); logs.Add(l2); logs.Add(l3); logs.Add(l4);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage2_switch_v1.png",
                new[]
                {
                    "SWITCH TO RANGED (SHIELD FOLD + SMG DEPLOY)",
                    "SWITCH TO RANGED (NO SHIELD)",
                    "SWITCH TO MELEE (SMG RETRACT + SHIELD OPEN + DRAW BATON)",
                    "SWITCH TO MELEE (NO SHIELD)"
                },
                new[] { swToRangedOpen, swToRangedBroken, swToMeleeOpen, swToMeleeBroken },
                scale: 2);

            // 2. Vertical Leap / Jump animations (All 4 loadout variants)
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_Jump", kit, BuildJumpPoses(true, true), out var jmpMeleeOpen, out string l5);
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_NoShield_Jump", kit, BuildJumpPoses(true, false), out var jmpMeleeBroken, out string l6);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_Jump", kit, BuildJumpPoses(false, true), out var jmpRangedFold, out string l7);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_NoShield_Jump", kit, BuildJumpPoses(false, false), out var jmpRangedBroken, out string l8);
            logs.Add(l5); logs.Add(l6); logs.Add(l7); logs.Add(l8);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage2_leap_v1.png",
                new[]
                {
                    "VERTICAL LEAP - MELEE (SHIELD OPEN)",
                    "VERTICAL LEAP - MELEE (SHIELD BROKEN)",
                    "VERTICAL LEAP - RANGED (SHIELD FOLDED)",
                    "VERTICAL LEAP - RANGED (SHIELD BROKEN)"
                },
                new[] { jmpMeleeOpen, jmpMeleeBroken, jmpRangedFold, jmpRangedBroken },
                scale: 2);

            // 3. Downward Slam / Fall animations (All 4 loadout variants)
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_Fall", kit, BuildFallSlamPoses(true, true), out var fallMeleeOpen, out string l9);
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_NoShield_Fall", kit, BuildFallSlamPoses(true, false), out var fallMeleeBroken, out string l10);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_Fall", kit, BuildFallSlamPoses(false, true), out var fallRangedFold, out string l11);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_NoShield_Fall", kit, BuildFallSlamPoses(false, false), out var fallRangedBroken, out string l12);
            logs.Add(l9); logs.Add(l10); logs.Add(l11); logs.Add(l12);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage2_slam_v1.png",
                new[]
                {
                    "DOWNWARD SLAM / FALL - MELEE (SHIELD OPEN)",
                    "DOWNWARD SLAM / FALL - MELEE (SHIELD BROKEN)",
                    "DOWNWARD SLAM / FALL - RANGED (SHIELD FOLDED)",
                    "DOWNWARD SLAM / FALL - RANGED (SHIELD BROKEN)"
                },
                new[] { fallMeleeOpen, fallMeleeBroken, fallRangedFold, fallRangedBroken },
                scale: 2);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[BossStage2] StanceSwitch, VerticalLeap & DownwardSlam baked cleanly! SceneDirty={SceneManager.GetActiveScene().isDirty}\n" +
                      string.Join("\n", logs));
        }

        private static BossRigCore.BossFramePose[] BuildToRangedPoses(bool withShield)
        {
            // Smooth 7-frame Mechanical Transition (continuous spatial & scale collapse!):
            // F1: Melee Guard (57px Open Shield)
            // F2: Crouch & Pull Shield Inward / Baton Drops Toward Holster
            // F3: Accordion Half-Fold (34px HalfFolded leaves sliding inward toward near forearm)
            // F4: Fold & Clamp (20px Folded Shield docks onto near forearm cuff, baton holstered)
            // F5: Hydraulic Pop + Dual Forearm SMGs Deploy
            // F6: Twin Barrel Aim Snap
            // F7: Final Ranged Ready
            var frames = new BossRigCore.BossFramePose[7];

            // F1: Melee Guard
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p0.TorsoAngleDeg = -7f; p0.HeadAngleDeg = 7f;
            p0.FrontUpperArmDeg = -20f; p0.FrontForearmBendDeg = 34f; p0.BatonRelativeAngleDeg = -124f;
            p0.BackUpperArmDeg = withShield ? 6f : -6f; p0.BackForearmBendDeg = withShield ? 78f : 68f;
            p0.ShieldOffset = new Vector2(-1f, -2f); p0.ShieldAngleDeg = -2f;
            p0.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            frames[0] = p0;

            // F2: Heavy Crouch + Hinge Stage 1 (-18 deg as wings begin folding over steel hinges!)
            var p1 = p0;
            p1.Label = "Hinge60";
            p1.TorsoAngleDeg = -13f; p1.HeadAngleDeg = 10f;
            p1.FrontThighDeg = 20f; p1.FrontKneeBendDeg = -40f;
            p1.BackThighDeg = -20f; p1.BackKneeBendDeg = -34f;
            p1.FrontUpperArmDeg = -32f; p1.FrontForearmBendDeg = 26f; p1.BatonRelativeAngleDeg = -142f;
            p1.BackUpperArmDeg = withShield ? 14f : 4f; p1.BackForearmBendDeg = 72f;
            p1.ShieldMode = withShield ? BossRigCore.ShieldMode.HingeFoldStage1 : BossRigCore.ShieldMode.BrokenGone;
            p1.ShieldAngleDeg = withShield ? -18f : 0f;
            p1.ShieldOffset = new Vector2(0f, -1f);
            frames[1] = p1;

            // F3: Hinge Stage 2 (-48 deg clamped swing toward forearm!) as Baton holsters & forearm rotates up
            var p2 = BossRigCore.BossFramePose.CreateDefaultRanged("Hinge135");
            p2.TorsoAngleDeg = -16f; p2.HeadAngleDeg = 12f;
            p2.FrontThighDeg = 24f; p2.FrontKneeBendDeg = -48f;
            p2.BackThighDeg = -24f; p2.BackKneeBendDeg = -38f;
            p2.FrontArmMode = BossRigCore.ArmMode.RetractedClaw;
            p2.BackArmMode = BossRigCore.ArmMode.RetractedClaw;
            p2.FrontUpperArmDeg = 16f; p2.FrontForearmBendDeg = 70f;
            p2.BackUpperArmDeg = 18f; p2.BackForearmBendDeg = 76f;
            p2.ShieldMode = withShield ? BossRigCore.ShieldMode.HingeFoldStage2 : BossRigCore.ShieldMode.BrokenGone;
            p2.ShieldAngleDeg = withShield ? -48f : 0f;
            p2.ShieldOffset = new Vector2(2f, -1f);
            p2.BatonMode = BossRigCore.BatonMode.HolsteredOnHip;
            frames[2] = p2;

            // F4: Clamped Shut 3-Layer Carapace locked longitudinally along forearm cuff!
            var p3 = p2;
            p3.Label = "FoldClamp";
            p3.TorsoAngleDeg = -14f; p3.HeadAngleDeg = 11f;
            p3.FrontUpperArmDeg = 22f; p3.FrontForearmBendDeg = 70f;
            p3.BackUpperArmDeg = 24f; p3.BackForearmBendDeg = 72f;
            p3.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p3.ShieldAngleDeg = 0f;
            p3.ShieldOffset = Vector2.zero;
            frames[3] = p3;

            // F5: Clank! Both Forearm SMGs slide forward out of cuffs, torso pops upward with dorsal steam puff
            var p4 = BossRigCore.BossFramePose.CreateDefaultRanged("SmgDeploy");
            p4.TorsoAngleDeg = -4f; p4.HeadAngleDeg = 4f;
            p4.FrontThighDeg = 16f; p4.FrontKneeBendDeg = -26f;
            p4.BackThighDeg = -18f; p4.BackKneeBendDeg = -22f;
            p4.FrontArmMode = BossRigCore.ArmMode.BuiltInSmgDeployed;
            p4.BackArmMode = BossRigCore.ArmMode.BuiltInSmgDeployed;
            p4.FrontUpperArmDeg = 28f; p4.FrontForearmBendDeg = 68f;
            p4.BackUpperArmDeg = 46f; p4.BackForearmBendDeg = 58f;
            p4.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p4.BatonMode = BossRigCore.BatonMode.HolsteredOnHip;
            p4.ShieldOffset = new Vector2(0f, 1f);
            p4.BoosterFlame = true; p4.BoosterStrength = 0.45f;
            frames[4] = p4;

            // F6: Level both barrels onto target
            var p5 = BossRigCore.BossFramePose.CreateDefaultRanged("AimSnap");
            p5.TorsoAngleDeg = -9f; p5.HeadAngleDeg = 9f;
            p5.BackUpperArmDeg = 41f; p5.BackForearmBendDeg = 61f;
            p5.FrontUpperArmDeg = 27f; p5.FrontForearmBendDeg = 67f;
            p5.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p5.ShieldOffset = new Vector2(0f, 1f);
            frames[5] = p5;

            // F7: Final Ranged Ready
            var p6 = BossRigCore.BossFramePose.CreateDefaultRanged("R_Ready");
            p6.TorsoAngleDeg = -8f; p6.HeadAngleDeg = 8f;
            p6.BackUpperArmDeg = 40f; p6.BackForearmBendDeg = 60f;
            p6.FrontUpperArmDeg = 26f; p6.FrontForearmBendDeg = 68f;
            p6.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p6.ShieldOffset = new Vector2(0f, 1f);
            frames[6] = p6;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildToMeleePoses(bool withShield)
        {
            // Exact reverse 7-frame mechanical unfold:
            // R_Ready -> SMG Retract -> Unclamp to HalfFold -> Open Shield Unfold + Draw Baton -> Shield Lock -> Settle -> M_Ready
            var frames = new BossRigCore.BossFramePose[7];

            // F1: Ranged Ready
            var p0 = BossRigCore.BossFramePose.CreateDefaultRanged("R_Ready");
            p0.TorsoAngleDeg = -8f; p0.HeadAngleDeg = 8f;
            p0.BackUpperArmDeg = 40f; p0.BackForearmBendDeg = 60f;
            p0.FrontUpperArmDeg = 26f; p0.FrontForearmBendDeg = 68f;
            p0.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p0.ShieldOffset = new Vector2(0f, 1f);
            frames[0] = p0;

            // F2: SMGs retract inside cuffs while Folded Shield unclips & begins tilting forward (-94 -> -78 deg)
            var p1 = BossRigCore.BossFramePose.CreateDefaultRanged("Retract");
            p1.TorsoAngleDeg = -13f; p1.HeadAngleDeg = 10f;
            p1.FrontThighDeg = 20f; p1.FrontKneeBendDeg = -36f;
            p1.BackThighDeg = -20f; p1.BackKneeBendDeg = -30f;
            p1.FrontArmMode = BossRigCore.ArmMode.RetractedClaw;
            p1.BackArmMode = BossRigCore.ArmMode.RetractedClaw;
            p1.FrontUpperArmDeg = 14f; p1.FrontForearmBendDeg = 72f;
            p1.BackUpperArmDeg = 28f; p1.BackForearmBendDeg = 68f;
            p1.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p1.ShieldAngleDeg = withShield ? 28f : 0f;
            p1.ShieldOffset = withShield ? new Vector2(5f, 1f) : Vector2.zero;
            frames[1] = p1;

            // F3: Hinge Stage 2 Unfold (-48 deg, held forward clear of chest!) while Front hand drops to grab Baton
            var p2 = BossRigCore.BossFramePose.CreateDefaultRanged("Unfold135");
            p2.TorsoAngleDeg = -16f; p2.HeadAngleDeg = 12f;
            p2.FrontThighDeg = 24f; p2.FrontKneeBendDeg = -46f;
            p2.BackThighDeg = -24f; p2.BackKneeBendDeg = -38f;
            p2.FrontArmMode = BossRigCore.ArmMode.RetractedClaw;
            p2.BackArmMode = BossRigCore.ArmMode.RetractedClaw;
            p2.FrontUpperArmDeg = -24f; p2.FrontForearmBendDeg = 28f;
            p2.BackUpperArmDeg = 20f; p2.BackForearmBendDeg = 74f;
            p2.ShieldMode = withShield ? BossRigCore.ShieldMode.HingeFoldStage2 : BossRigCore.ShieldMode.BrokenGone;
            p2.ShieldAngleDeg = withShield ? -48f : 0f;
            p2.ShieldOffset = new Vector2(3f, -1f);
            p2.BatonMode = BossRigCore.BatonMode.HolsteredOnHip;
            frames[2] = p2;

            // F4: Hinge Stage 1 Swing Open (-18 deg, 75% extended in front guard) as Baton draws clear of holster
            var p3 = BossRigCore.BossFramePose.CreateDefaultMelee("Unfold60");
            p3.TorsoAngleDeg = -13f; p3.HeadAngleDeg = 10f;
            p3.FrontThighDeg = 22f; p3.FrontKneeBendDeg = -42f;
            p3.BackThighDeg = -22f; p3.BackKneeBendDeg = -34f;
            p3.FrontUpperArmDeg = -32f; p3.FrontForearmBendDeg = 24f; p3.BatonRelativeAngleDeg = -140f;
            p3.BackUpperArmDeg = withShield ? 14f : 4f; p3.BackForearmBendDeg = 76f;
            p3.ShieldMode = withShield ? BossRigCore.ShieldMode.HingeFoldStage1 : BossRigCore.ShieldMode.BrokenGone;
            p3.ShieldAngleDeg = withShield ? -18f : 0f;
            p3.ShieldOffset = new Vector2(1f, -1f);
            frames[3] = p3;

            // F5: Full 57px Open Shield Slams Vertical + Baton Whip Down-Forward
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("ShieldLock");
            p4.TorsoAngleDeg = -5f; p4.HeadAngleDeg = 5f;
            p4.FrontUpperArmDeg = -16f; p4.FrontForearmBendDeg = 38f; p4.BatonRelativeAngleDeg = -114f;
            p4.BackUpperArmDeg = withShield ? 4f : -10f; p4.BackForearmBendDeg = 82f;
            p4.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p4.ShieldAngleDeg = -4f; p4.ShieldOffset = new Vector2(-1f, -3f);
            frames[4] = p4;

            // F6: Heavy piston settle
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("Settle");
            p5.TorsoAngleDeg = -9f; p5.HeadAngleDeg = 9f;
            p5.FrontThighDeg = 16f; p5.FrontKneeBendDeg = -28f;
            p5.BackThighDeg = -18f; p5.BackKneeBendDeg = -24f;
            p5.FrontUpperArmDeg = -21f; p5.FrontForearmBendDeg = 35f; p5.BatonRelativeAngleDeg = -122f;
            p5.BackUpperArmDeg = withShield ? 7f : -6f; p5.BackForearmBendDeg = withShield ? 79f : 70f;
            p5.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p5.ShieldOffset = new Vector2(-1f, -2f);
            frames[5] = p5;

            // F7: Final Melee Ready
            var p6 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p6.TorsoAngleDeg = -7f; p6.HeadAngleDeg = 7f;
            p6.FrontUpperArmDeg = -20f; p6.FrontForearmBendDeg = 34f; p6.BatonRelativeAngleDeg = -124f;
            p6.BackUpperArmDeg = withShield ? 6f : -6f; p6.BackForearmBendDeg = withShield ? 78f : 68f;
            p6.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            p6.ShieldOffset = new Vector2(-1f, -2f);
            frames[6] = p6;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildJumpPoses(bool melee, bool withShield)
        {
            // 5-frame Vertical Leap:
            // F1(Coil) -> F2(Booster Launch!) -> F3(Ascent Tuck) -> F4(Apex Crest) -> F5(Heavy Land Crush)
            var frames = new BossRigCore.BossFramePose[5];

            BossRigCore.BossFramePose MakeBase(string label)
            {
                var b = melee
                    ? BossRigCore.BossFramePose.CreateDefaultMelee(label)
                    : BossRigCore.BossFramePose.CreateDefaultRanged(label);
                b.ShieldMode = melee
                    ? (withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone)
                    : (withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone);
                return b;
            }

            // F1: Deep heavy hydraulic squat charging jump boosters (0.14s telegraph)
            var f0 = MakeBase("Coil");
            f0.TorsoAngleDeg = -18f; f0.HeadAngleDeg = 14f;
            f0.FrontThighDeg = 34f; f0.FrontKneeBendDeg = -64f;
            f0.BackThighDeg = -18f; f0.BackKneeBendDeg = -58f;
            if (melee)
            {
                f0.FrontUpperArmDeg = -32f; f0.FrontForearmBendDeg = 42f; f0.BatonRelativeAngleDeg = -130f;
                f0.BackUpperArmDeg = withShield ? 10f : -12f; f0.BackForearmBendDeg = withShield ? 78f : 72f;
                f0.ShieldOffset = new Vector2(-1f, -2f); f0.ShieldAngleDeg = -5f;
            }
            else
            {
                f0.BackUpperArmDeg = 32f; f0.BackForearmBendDeg = 72f;
                f0.FrontUpperArmDeg = 18f; f0.FrontForearmBendDeg = 78f;
                f0.ShieldOffset = new Vector2(0f, 1f);
            }
            f0.BoosterFlame = true; f0.BoosterStrength = 0.6f;
            f0.SnapLowestToZero = true;
            frames[0] = f0;

            // F2: Explosive Takeoff — legs kick downward-back, big blue dorsal thruster flame!
            var f1 = MakeBase("Launch");
            f1.BodyDy = 9f;
            f1.SnapLowestToZero = false;
            f1.TorsoAngleDeg = -6f; f1.HeadAngleDeg = 5f;
            f1.FrontThighDeg = -12f; f1.FrontKneeBendDeg = -22f;
            f1.BackThighDeg = -26f; f1.BackKneeBendDeg = -14f;
            if (melee)
            {
                f1.FrontUpperArmDeg = -24f; f1.FrontForearmBendDeg = 40f; f1.BatonRelativeAngleDeg = -118f;
                f1.BackUpperArmDeg = withShield ? 16f : 10f; f1.BackForearmBendDeg = 76f;
                f1.ShieldOffset = new Vector2(0f, -1f); f1.ShieldAngleDeg = -4f;
            }
            else
            {
                f1.BackUpperArmDeg = 46f; f1.BackForearmBendDeg = 58f;
                f1.FrontUpperArmDeg = 30f; f1.FrontForearmBendDeg = 68f;
                f1.ShieldOffset = new Vector2(0f, 1f);
            }
            f1.BoosterFlame = true; f1.BoosterStrength = 1.25f;
            frames[1] = f1;

            // F3: Ascending Knee Tuck — front knee hiked high, compact heavy projectile in mid-air!
            var f2 = MakeBase("Ascent");
            f2.BodyDy = 13f;
            f2.SnapLowestToZero = false;
            f2.TorsoAngleDeg = -11f; f2.HeadAngleDeg = 8f;
            f2.FrontThighDeg = 36f; f2.FrontKneeBendDeg = -76f;
            f2.BackThighDeg = -8f; f2.BackKneeBendDeg = -52f;
            if (melee)
            {
                f2.FrontUpperArmDeg = -16f; f2.FrontForearmBendDeg = 44f; f2.BatonRelativeAngleDeg = -110f;
                f2.BackUpperArmDeg = withShield ? 12f : 14f; f2.BackForearmBendDeg = 78f;
                f2.ShieldOffset = new Vector2(0f, -1f); f2.ShieldAngleDeg = -6f;
            }
            else
            {
                f2.BackUpperArmDeg = 42f; f2.BackForearmBendDeg = 62f;
                f2.FrontUpperArmDeg = 28f; f2.FrontForearmBendDeg = 66f;
                f2.ShieldOffset = new Vector2(0f, 1f);
            }
            f2.BoosterFlame = true; f2.BoosterStrength = 1.0f;
            frames[2] = f2;

            // F4: Apex Crest — looking slightly downward scanning player below!
            var f3 = f2;
            f3.Label = "Apex";
            f3.BodyDy = 14f;
            f3.TorsoAngleDeg = -14f; f3.HeadAngleDeg = 4f;
            f3.FrontThighDeg = 26f; f3.FrontKneeBendDeg = -60f;
            f3.BackThighDeg = -14f; f3.BackKneeBendDeg = -46f;
            f3.BoosterFlame = true; f3.BoosterStrength = 0.55f;
            frames[3] = f3;

            // F5: Heavy Crunch Impact Landing
            var f4 = f0;
            f4.Label = "Land";
            f4.BodyDy = 0f;
            f4.TorsoAngleDeg = -20f; f4.HeadAngleDeg = 14f;
            f4.FrontThighDeg = 36f; f4.FrontKneeBendDeg = -68f;
            f4.BackThighDeg = -20f; f4.BackKneeBendDeg = -62f;
            f4.BoosterFlame = false;
            f4.SnapLowestToZero = true;
            frames[4] = f4;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildFallSlamPoses(bool melee, bool withShield)
        {
            // 4-frame DownwardSlam / Fall:
            // F1(DropInvert) -> F2(MeteorPlunge) -> F3(ImpactCrush) -> F4(HydraulicRecover)
            var frames = new BossRigCore.BossFramePose[4];

            BossRigCore.BossFramePose MakeBase(string label)
            {
                var b = melee
                    ? BossRigCore.BossFramePose.CreateDefaultMelee(label)
                    : BossRigCore.BossFramePose.CreateDefaultRanged(label);
                b.ShieldMode = melee
                    ? (withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone)
                    : (withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone);
                return b;
            }

            // F1: Drop anticipation — body tilts nose-down to plunge through platform
            var f0 = MakeBase("DropPrep");
            f0.BodyDy = 11f;
            f0.SnapLowestToZero = false;
            f0.TorsoAngleDeg = -15f; f0.HeadAngleDeg = 5f;
            f0.FrontThighDeg = 22f; f0.FrontKneeBendDeg = -48f;
            f0.BackThighDeg = -10f; f0.BackKneeBendDeg = -42f;
            if (melee)
            {
                f0.FrontUpperArmDeg = -8f; f0.FrontForearmBendDeg = 54f; f0.BatonRelativeAngleDeg = -96f;
                f0.BackUpperArmDeg = withShield ? 10f : 6f; f0.BackForearmBendDeg = 76f;
                f0.ShieldOffset = new Vector2(0f, -2f); f0.ShieldAngleDeg = -4f;
            }
            else
            {
                f0.BackUpperArmDeg = 36f; f0.BackForearmBendDeg = 68f;
                f0.FrontUpperArmDeg = 20f; f0.FrontForearmBendDeg = 76f;
                f0.ShieldOffset = new Vector2(0f, 1f);
            }
            f0.BoosterFlame = true; f0.BoosterStrength = 0.5f;
            frames[0] = f0;

            // F2: High-velocity dive slam — feet & shield angled to crush ground below!
            var f1 = MakeBase("Plunge");
            f1.BodyDy = 8f;
            f1.SnapLowestToZero = false;
            f1.TorsoAngleDeg = -20f; f1.HeadAngleDeg = 8f;
            f1.FrontThighDeg = 18f; f1.FrontKneeBendDeg = -34f;
            f1.BackThighDeg = -24f; f1.BackKneeBendDeg = -28f;
            if (melee)
            {
                // Baton cocked high above shoulder/head cowl ready to pulverize ground on impact
                f1.FrontUpperArmDeg = 126f; f1.FrontForearmBendDeg = 22f; f1.BatonRelativeAngleDeg = -50f;
                f1.BackUpperArmDeg = withShield ? 14f : 26f; f1.BackForearmBendDeg = 72f;
                f1.ShieldOffset = new Vector2(1f, -5f); f1.ShieldAngleDeg = -8f;
            }
            else
            {
                // Aim downward-forward while diving
                f1.BackUpperArmDeg = 24f; f1.BackForearmBendDeg = 62f;
                f1.FrontUpperArmDeg = 10f; f1.FrontForearmBendDeg = 70f;
                f1.ShieldOffset = new Vector2(0f, 1f);
            }
            f1.BoosterFlame = true; f1.BoosterStrength = 1.15f;
            frames[1] = f1;

            // F3: Ground Shatter Impact Crunch — deep wide squat, baton/arms slammed down-forward hard!
            var f2 = MakeBase("ImpactCrush");
            f2.TorsoAngleDeg = -22f; f2.HeadAngleDeg = 16f;
            f2.FrontThighDeg = 38f; f2.FrontKneeBendDeg = -72f;
            f2.BackThighDeg = -24f; f2.BackKneeBendDeg = -64f;
            if (melee)
            {
                f2.FrontUpperArmDeg = 18f; f2.FrontForearmBendDeg = 62f; f2.BatonRelativeAngleDeg = -96f;
                f2.BackUpperArmDeg = withShield ? 4f : -12f; f2.BackForearmBendDeg = 80f;
                f2.ShieldOffset = new Vector2(1f, -4f); f2.ShieldAngleDeg = -6f;
            }
            else
            {
                f2.BackUpperArmDeg = 32f; f2.BackForearmBendDeg = 70f;
                f2.FrontUpperArmDeg = 16f; f2.FrontForearmBendDeg = 76f;
                f2.ShieldOffset = new Vector2(0f, 1f);
            }
            f2.SnapLowestToZero = true;
            frames[2] = f2;

            // F4: Hydraulic rise back toward ready stance
            var f3 = MakeBase("Recover");
            f3.TorsoAngleDeg = -12f; f3.HeadAngleDeg = 10f;
            f3.FrontThighDeg = 22f; f3.FrontKneeBendDeg = -38f;
            f3.BackThighDeg = -18f; f3.BackKneeBendDeg = -32f;
            if (melee)
            {
                f3.FrontUpperArmDeg = -14f; f3.FrontForearmBendDeg = 38f; f3.BatonRelativeAngleDeg = -116f;
                f3.BackUpperArmDeg = withShield ? 6f : -8f; f3.BackForearmBendDeg = withShield ? 78f : 70f;
                f3.ShieldOffset = new Vector2(-1f, -2f); f3.ShieldAngleDeg = -3f;
            }
            else
            {
                f3.BackUpperArmDeg = 38f; f3.BackForearmBendDeg = 62f;
                f3.FrontUpperArmDeg = 24f; f3.FrontForearmBendDeg = 70f;
                f3.ShieldOffset = new Vector2(0f, 1f);
            }
            f3.SnapLowestToZero = true;
            frames[3] = f3;

            return frames;
        }
    }
}
#endif
