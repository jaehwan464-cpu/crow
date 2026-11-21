#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor.Boss
{
    /// <summary>
    /// Stage 1 Baker for Boss_SecurityRobot:
    /// - Saves modular parts kit under Assets/Sprites/Boss/Parts/
    /// - Generates 4 Stance comparison preview (Melee Open/Broken, Ranged Folded/Broken)
    /// - Bakes 4 Idle animations (2 frames each) + matching _Eye sheets
    /// - Bakes 4 Combat Walk/March animations (6 frames each) + matching _Eye sheets
    /// Does not modify scenes, prefabs, or runtime scripts yet.
    /// </summary>
    public static class BossStage1PartsAndLocomotionBaker
    {
        [MenuItem("Crow/Sprites/Boss/1. Generate Parts & Bake Stage 1 (Stances, Idle, Walk)")]
        public static void BakeStage1()
        {
            BossRigCore.BossPartsKit kit = BossRigCore.BuildPartsKit();

            // 1. Export individual parts PNGs
            BossRigCore.SavePartPng(kit.Head, $"{BossRigCore.PartsDir}/01_Head.png");
            BossRigCore.SavePartPng(kit.HeadEyeMask, $"{BossRigCore.PartsDir}/01B_Head_EyeMask.png");
            BossRigCore.SavePartPng(kit.Torso, $"{BossRigCore.PartsDir}/02_Torso.png");
            BossRigCore.SavePartPng(kit.Pelvis, $"{BossRigCore.PartsDir}/03_Pelvis.png");
            BossRigCore.SavePartPng(kit.ArmRightUpper, $"{BossRigCore.PartsDir}/04_Arm_R_Upper.png");
            BossRigCore.SavePartPng(kit.ForearmRightRetracted, $"{BossRigCore.PartsDir}/05_Arm_R_Retracted.png");
            BossRigCore.SavePartPng(kit.ForearmRightSmg, $"{BossRigCore.PartsDir}/05B_Arm_R_SMG.png");
            BossRigCore.SavePartPng(kit.ArmLeftUpper, $"{BossRigCore.PartsDir}/06_Arm_L_Upper.png");
            BossRigCore.SavePartPng(kit.ForearmLeftRetracted, $"{BossRigCore.PartsDir}/07_Arm_L_Retracted.png");
            BossRigCore.SavePartPng(kit.ForearmLeftSmg, $"{BossRigCore.PartsDir}/07B_Arm_L_SMG.png");
            BossRigCore.SavePartPng(kit.Baton, $"{BossRigCore.PartsDir}/08A_Baton.png");
            BossRigCore.SavePartPng(kit.BatonHolstered, $"{BossRigCore.PartsDir}/08A_Baton_Holstered.png");
            BossRigCore.SavePartPng(kit.ShieldOpen, $"{BossRigCore.PartsDir}/08B_Shield_Open.png");
            BossRigCore.SavePartPng(kit.ShieldFolded, $"{BossRigCore.PartsDir}/08B_Shield_Folded.png");
            BossRigCore.SavePartPng(kit.ThighFront, $"{BossRigCore.PartsDir}/09_Thigh_Front.png");
            BossRigCore.SavePartPng(kit.CalfFront, $"{BossRigCore.PartsDir}/10_Calf_Front.png");
            BossRigCore.SavePartPng(kit.ThighBack, $"{BossRigCore.PartsDir}/11_Thigh_Back.png");
            BossRigCore.SavePartPng(kit.CalfBack, $"{BossRigCore.PartsDir}/12_Calf_Back.png");

            List<string> logs = new List<string>();

            // 2. Stance Comparison Sheet (clean 4 Boss loadouts without reference trooper)
            Color32[][] stanceFrames = new Color32[4][];
            BossRigCore.BossFramePose[] stancePoses =
            {
                BuildMeleeIdlePoses(true)[0],
                BuildMeleeIdlePoses(false)[0],
                BuildRangedIdlePoses(true)[0],
                BuildRangedIdlePoses(false)[0]
            };
            for (int i = 0; i < 4; i++)
            {
                string m = BossRigCore.AssembleFrame(kit, stancePoses[i], true, out Color32[] b, out Color32[] e);
                BossRigCore.CompositeEyeIntoBodyForPreview(b, e, BossRigCore.FrameW, BossRigCore.FrameH);
                stanceFrames[i] = b;
                logs.Add($"Stance[{i}:{stancePoses[i].Label}]:{m}");
            }
            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stances_v1.png",
                new[] { "F1 MELEE OPEN | F2 MELEE BROKEN | F3 RANGED FOLD | F4 RANGED BROKEN" },
                new[] { stanceFrames },
                scale: 3);

            // 3. Bake 4 Idle variants
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_Idle", kit, BuildMeleeIdlePoses(true), out var idleMeleeOpen, out string l1);
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_NoShield_Idle", kit, BuildMeleeIdlePoses(false), out var idleMeleeBroken, out string l2);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_Idle", kit, BuildRangedIdlePoses(true), out var idleRangedFold, out string l3);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_NoShield_Idle", kit, BuildRangedIdlePoses(false), out var idleRangedBroken, out string l4);
            logs.Add(l1); logs.Add(l2); logs.Add(l3); logs.Add(l4);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage1_idle_v1.png",
                new[]
                {
                    "MELEE IDLE (SHIELD OPEN)",
                    "MELEE IDLE (SHIELD BROKEN)",
                    "RANGED IDLE (SHIELD FOLDED + DUAL SMG)",
                    "RANGED IDLE (SHIELD BROKEN + DUAL SMG)"
                },
                new[] { idleMeleeOpen, idleMeleeBroken, idleRangedFold, idleRangedBroken },
                scale: 3);

            // 4. Bake 4 Combat Walk/March variants (6 frames each)
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_Walk", kit, BuildWalkPoses(true, true), out var walkMeleeOpen, out string l5);
            BossRigCore.ExportDualAnimationSheets("Boss_Melee_NoShield_Walk", kit, BuildWalkPoses(true, false), out var walkMeleeBroken, out string l6);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_Walk", kit, BuildWalkPoses(false, true), out var walkRangedFold, out string l7);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_NoShield_Walk", kit, BuildWalkPoses(false, false), out var walkRangedBroken, out string l8);
            logs.Add(l5); logs.Add(l6); logs.Add(l7); logs.Add(l8);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage1_walk_v1.png",
                new[]
                {
                    "MELEE MARCH (SHIELD OPEN)",
                    "MELEE MARCH (SHIELD BROKEN)",
                    "RANGED MARCH (SHIELD FOLDED + DUAL SMG)",
                    "RANGED MARCH (SHIELD BROKEN + DUAL SMG)"
                },
                new[] { walkMeleeOpen, walkMeleeBroken, walkRangedFold, walkRangedBroken },
                scale: 2);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[BossStage1] Parts, Stances & Stage 1 Idle/Walk baked cleanly! SceneDirty={SceneManager.GetActiveScene().isDirty}\n" +
                      string.Join("\n", logs));
        }

        private static BossRigCore.BossFramePose[] BuildMeleeIdlePoses(bool withShield)
        {
            var f0 = BossRigCore.BossFramePose.CreateDefaultMelee(withShield ? "M_Open" : "M_Broke");
            f0.TorsoAngleDeg = -7f;
            f0.HeadAngleDeg = 7f;
            f0.FrontUpperArmDeg = -20f;
            f0.FrontForearmBendDeg = 34f;
            f0.BatonRelativeAngleDeg = -124f;
            if (withShield)
            {
                // Elbow bent naturally at ribs, bracing tower breach shield tightly in front of torso
                f0.BackUpperArmDeg = 6f;
                f0.BackForearmBendDeg = 78f;
                f0.ShieldOffset = new Vector2(-1f, -2f);
                f0.ShieldAngleDeg = -2f;
            }
            else
            {
                // Empty far arm tucked into tight brawler guard once shield is shattered
                f0.BackUpperArmDeg = -6f;
                f0.BackForearmBendDeg = 68f;
            }
            f0.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;

            var f1 = f0;
            f1.Label = f0.Label + "_2";
            f1.TorsoAngleDeg = -9f;
            f1.HeadAngleDeg = 9f;
            f1.FrontUpperArmDeg = -22f;
            f1.FrontForearmBendDeg = 38f;
            f1.BatonRelativeAngleDeg = -120f;
            f1.BackUpperArmDeg = withShield ? 4f : -8f;
            f1.BackForearmBendDeg = withShield ? 80f : 72f;
            f1.FrontKneeBendDeg = -26f;
            f1.BackKneeBendDeg = -22f;
            f1.ShieldOffset = new Vector2(-1f, -3f);
            return new[] { f0, f1 };
        }

        private static BossRigCore.BossFramePose[] BuildRangedIdlePoses(bool withFoldedShield)
        {
            var f0 = BossRigCore.BossFramePose.CreateDefaultRanged(withFoldedShield ? "R_Fold" : "R_Broke");
            f0.TorsoAngleDeg = -8f;
            f0.HeadAngleDeg = 8f;
            // Push Front/Right upper arm forward (+28 deg) so both arms reach matching full length in Ranged stance,
            // with Back/Left arm angled slightly higher (+42/+58) for crisp staggered upper/lower SMG barrel separation!
            f0.BackUpperArmDeg = 40f;
            f0.BackForearmBendDeg = 60f;
            f0.FrontUpperArmDeg = 26f;
            f0.FrontForearmBendDeg = 68f;
            f0.ShieldMode = withFoldedShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
            f0.ShieldOffset = new Vector2(0f, 1f);

            var f1 = f0;
            f1.Label = f0.Label + "_2";
            f1.TorsoAngleDeg = -10f;
            f1.HeadAngleDeg = 10f;
            f1.BackUpperArmDeg = 39f;
            f1.BackForearmBendDeg = 63f;
            f1.FrontUpperArmDeg = 25f;
            f1.FrontForearmBendDeg = 71f;
            f1.FrontKneeBendDeg = -26f;
            f1.BackKneeBendDeg = -22f;
            return new[] { f0, f1 };
        }

        private static BossRigCore.BossFramePose[] BuildWalkPoses(bool melee, bool withShield)
        {
            // 6-frame heavy mech combat power-stride (~5.4..6.75 u/s):
            // Aggressive forward torso lean (-10..-12 deg), big alternating knee drive,
            // crisp counter-balance arms/shield/dual-SMGs, grounded on every frame.
            // F1: Front Contact / Weight Plant
            // F2: Front Drive Compression (Body drops into heavy plant)
            // F3: Front Push-Off / Back Knee Swing Through
            // F4: Back Contact / Weight Plant
            // F5: Back Drive Compression
            // F6: Back Push-Off / Front Knee Swing Through

            float[] torsoDeg = { -10f, -12f, -9f, -10f, -12f, -9f };
            float[] headDeg = { 7f, 8f, 6f, 7f, 8f, 6f };

            float[] fThigh = { 28f, 8f, -24f, -26f, -12f, 34f };
            float[] fKnee = { -12f, -24f, -16f, -14f, -48f, -24f };
            float[] bThigh = { -26f, -12f, 34f, 28f, 8f, -24f };
            float[] bKnee = { -14f, -48f, -24f, -12f, -24f, -16f };

            string[] labels = { "PlantF", "DriveF", "PassF", "PlantB", "DriveB", "PassB" };
            var frames = new BossRigCore.BossFramePose[6];

            for (int i = 0; i < 6; i++)
            {
                var p = melee
                    ? BossRigCore.BossFramePose.CreateDefaultMelee(labels[i])
                    : BossRigCore.BossFramePose.CreateDefaultRanged(labels[i]);

                p.TorsoAngleDeg = torsoDeg[i];
                p.HeadAngleDeg = headDeg[i];
                p.PelvisAngleDeg = torsoDeg[i] * 0.4f;
                p.FrontThighDeg = fThigh[i];
                p.FrontKneeBendDeg = fKnee[i];
                p.BackThighDeg = bThigh[i];
                p.BackKneeBendDeg = bKnee[i];

                if (melee)
                {
                    p.ShieldMode = withShield ? BossRigCore.ShieldMode.OpenOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
                    float armSwing = i < 3 ? -10f : 12f;
                    if (withShield)
                    {
                        // Tucked elbow bracing breach shield tight against forward torso while stomping forward
                        p.BackUpperArmDeg = 8f + (i == 1 || i == 4 ? -3f : 2f);
                        p.BackForearmBendDeg = 78f;
                        p.ShieldOffset = new Vector2(-1f, (i == 1 || i == 4) ? -3f : -2f);
                        p.ShieldAngleDeg = -3f;
                    }
                    else
                    {
                        p.BackUpperArmDeg = -8f - armSwing * 0.7f;
                        p.BackForearmBendDeg = 68f;
                    }
                    p.FrontUpperArmDeg = -20f + armSwing;
                    p.FrontForearmBendDeg = 34f + (i < 3 ? 6f : -4f);
                    p.BatonRelativeAngleDeg = -124f;
                }
                else
                {
                    p.ShieldMode = withShield ? BossRigCore.ShieldMode.FoldedOnFrontArm : BossRigCore.ShieldMode.BrokenGone;
                    // Level twin SMG guns cleanly separated vertically + stride recoil bob
                    float recoilBob = (i == 1 || i == 4) ? -3f : 2f;
                    p.BackUpperArmDeg = 41f - recoilBob;
                    p.BackForearmBendDeg = 61f;
                    p.FrontUpperArmDeg = 27f + recoilBob;
                    p.FrontForearmBendDeg = 68f;
                    p.ShieldOffset = new Vector2(0f, 1f);
                }

                frames[i] = p;
            }
            return frames;
        }
    }
}
#endif
