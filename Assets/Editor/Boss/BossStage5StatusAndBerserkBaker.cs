#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor.Boss
{
    /// <summary>
    /// Stage 5 Baker for Boss_SecurityRobot Status, HP 4 Shield Break, HP 1 Berserk & End States:
    /// - Status/End: Boss_ShieldBreakGroggy (8f), Boss_Down (4f), Boss_Dead (8f)
    /// - Berserk Melee (HP 1): Boss_Berserk_MeleeRush (6f), Boss_Berserk_MeleeSwing (7f), Boss_Berserk_MeleeThrow (8f)
    /// - Berserk Ranged (HP 1): Boss_Berserk_RangedBarrage (6f), Boss_Berserk_RangedArmBlowout (6f)
    /// Outputs synced Body + _Eye sheets for all 8 animations and 3 labeled previews.
    /// </summary>
    public static class BossStage5StatusAndBerserkBaker
    {
        [MenuItem("Crow/Sprites/Boss/5. Bake Stage 5 (Groggy, Berserk, Down, Dead)")]
        public static void BakeStage5()
        {
            BossRigCore.BossPartsKit kit = BossRigCore.BuildPartsKit();
            List<string> logs = new List<string>();

            // 1. Shield Break Groggy + Down (Melee empty / Ranged armless) + Final Dead (Melee / Ranged armless)
            BossRigCore.ExportDualAnimationSheets("Boss_ShieldBreakGroggy", kit, BuildShieldBreakGroggyPoses(), out var groggy, out string l1);
            BossRigCore.ExportDualAnimationSheets("Boss_Down", kit, BuildDownPoses(armless: false), out var downMelee, out string l2);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_Down", kit, BuildDownPoses(armless: true), out var downRanged, out string l2b);
            BossRigCore.ExportDualAnimationSheets("Boss_Dead", kit, BuildDeadPoses(armless: false), out var deadMelee, out string l3);
            BossRigCore.ExportDualAnimationSheets("Boss_Ranged_Dead", kit, BuildDeadPoses(armless: true), out var deadRanged, out string l3b);
            logs.Add(l1); logs.Add(l2); logs.Add(l2b); logs.Add(l3); logs.Add(l3b);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage5_groggy_down_dead_v1.png",
                new[]
                {
                    "HP 4 SHIELD BREAK GROGGY (1.0S SHOCK STAGGER, 8F)",
                    "HP 1 DOWN - MELEE (BATON THROWN, OFFLINE, 4F)",
                    "HP 1 DOWN - RANGED (ARMLESS SHATTERED SOCKETS, OFFLINE, 4F)",
                    "FINAL EXECUTION DEAD - MELEE (MEGA EXPLOSION -> SHATTERED WRECK, 8F)",
                    "FINAL EXECUTION DEAD - RANGED ARMLESS (MEGA EXPLOSION -> SHATTERED WRECK, 8F)"
                },
                new[] { groggy, downMelee, downRanged, deadMelee, deadRanged },
                scale: 2);

            // 2. HP 1 Berserk - Melee Stance (Rush x3 -> Swing x3 -> Baton Throw -> Slump)
            BossRigCore.ExportDualAnimationSheets("Boss_Berserk_MeleeRush", kit, BuildBerserkMeleeRushPoses(), out var bRush, out string l4);
            BossRigCore.ExportDualAnimationSheets("Boss_Berserk_MeleeSwing", kit, BuildBerserkMeleeSwingPoses(), out var bSwing, out string l5);
            BossRigCore.ExportDualAnimationSheets("Boss_Berserk_MeleeThrow", kit, BuildBerserkMeleeThrowPoses(), out var bThrow, out string l6);
            logs.Add(l4); logs.Add(l5); logs.Add(l6);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage5_berserk_melee_v1.png",
                new[]
                {
                    "HP 1 BERSERK MELEE - HIGH-SPEED LANCE RUSH (6F)",
                    "HP 1 BERSERK MELEE - FIERCE LUNGE SWING (7F)",
                    "HP 1 BERSERK MELEE - LASER AIM -> BATON THROW -> SLUMP (8F)"
                },
                new[] { bRush, bSwing, bThrow },
                scale: 2);

            // 3. HP 1 Berserk - Ranged Stance (3.4s Strafe Barrage -> Both Arms Detach/Blow Off -> Armless Down!)
            DeleteAssetIfExists($"{BossRigCore.SheetsDir}/Boss_Berserk_RangedOverheatDown.png");
            DeleteAssetIfExists($"{BossRigCore.SheetsDir}/Boss_Berserk_RangedOverheatDown_Eye.png");
            BossRigCore.ExportDualAnimationSheets("Boss_Berserk_RangedBarrage", kit, BuildBerserkRangedBarragePoses(), out var bBarrage, out string l7);
            BossRigCore.ExportDualAnimationSheets("Boss_Berserk_RangedArmBlowout", kit, BuildBerserkRangedArmBlowoutPoses(), out var bBlowout, out string l8);
            logs.Add(l7); logs.Add(l8);

            BossRigCore.SaveLabeledPreviewGrid(
                $"{BossRigCore.PreviewsDir}/preview_boss_stage5_berserk_ranged_v1.png",
                new[]
                {
                    "HP 1 BERSERK RANGED - STRAFE DUAL-SMG BARRAGE (6F)",
                    "HP 1 BERSERK RANGED - BOTH ARMS BLOW OFF -> ARMLESS DOWN (6F)"
                },
                new[] { bBarrage, bBlowout },
                scale: 2);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[BossStage5] Status, Berserk & End animations baked cleanly! SceneDirty={SceneManager.GetActiveScene().isDirty}\n" +
                      string.Join("\n", logs));
        }

        private static BossRigCore.BossFramePose[] BuildShieldBreakGroggyPoses()
        {
            // HP 4 BreakShield(): Blue electric shatter explosion + staggering recoil -> 1.0s stunned recover!
            var frames = new BossRigCore.BossFramePose[8];

            // F1: Shatter Moment! Blue electrical explosion blows shield off front arm
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Shatter1");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = 14f; p0.HeadAngleDeg = -12f; p0.BodyDy = -2f;
            p0.FrontUpperArmDeg = -34f; p0.FrontForearmBendDeg = 22f; p0.BatonRelativeAngleDeg = -132f;
            p0.BackUpperArmDeg = -28f; p0.BackForearmBendDeg = 46f;
            p0.DimEye = true;
            p0.StatusVfx = BossRigCore.StatusVfxMode.ShieldShatterBlue;
            p0.StatusVfxScale = 1.15f;
            frames[0] = p0;

            // F2: Heavy Backward Shock Stagger
            var p1 = p0;
            p1.Label = "Shatter2";
            p1.TorsoAngleDeg = 20f; p1.HeadAngleDeg = -16f; p1.BodyDy = -4f;
            p1.FrontThighDeg = 28f; p1.FrontKneeBendDeg = -52f;
            p1.BackThighDeg = -26f; p1.BackKneeBendDeg = -38f;
            p1.StatusVfxScale = 0.85f;
            frames[1] = p1;

            // F3: Hunched Tremor Rebound
            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("Groggy1");
            p2.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = -20f; p2.HeadAngleDeg = 16f; p2.BodyDy = -6f;
            p2.FrontThighDeg = 32f; p2.FrontKneeBendDeg = -64f;
            p2.BackThighDeg = -20f; p2.BackKneeBendDeg = -46f;
            p2.FrontUpperArmDeg = -14f; p2.FrontForearmBendDeg = 16f;
            p2.BackUpperArmDeg = -10f; p2.BackForearmBendDeg = 34f;
            p2.DimEye = true;
            frames[2] = p2;

            // F4: Short-circuit tremor sway left
            var p3 = p2;
            p3.Label = "Groggy2";
            p3.TorsoAngleDeg = -14f; p3.HeadAngleDeg = 11f; p3.BodyDy = -5f;
            p3.DimEye = false; // flicker
            frames[3] = p3;

            // F5: Second stun sag
            var p4 = p2;
            p4.Label = "Groggy3";
            p4.TorsoAngleDeg = -22f; p4.HeadAngleDeg = 17f; p4.BodyDy = -7f;
            p4.DimEye = true;
            p4.StatusVfx = BossRigCore.StatusVfxMode.WreckSmoke;
            p4.StatusVfxScale = 0.75f;
            frames[4] = p4;

            // F6: Reboot stagger lift
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("BootUp");
            p5.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p5.TorsoAngleDeg = -14f; p5.HeadAngleDeg = 12f; p5.BodyDy = -3f;
            frames[5] = p5;

            // F7: Lock back into NoShield guard
            var p6 = BossRigCore.BossFramePose.CreateDefaultMelee("Recover");
            p6.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p6.TorsoAngleDeg = -9f; p6.HeadAngleDeg = 8f;
            frames[6] = p6;

            // F8: Ready NoShield
            var p7 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p7.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p7.BackUpperArmDeg = -6f; p7.BackForearmBendDeg = 68f;
            frames[7] = p7;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildDownPoses(bool armless)
        {
            // 3.0s Post-Berserk Down:
            // Melee: baton thrown, empty retracted arms on knees.
            // Ranged: BOTH ARMS DETACHED / BLOWN OFF -> bare charred shoulder sockets kneeling offline!
            var frames = new BossRigCore.BossFramePose[4];

            // F1: Heavy Kneeling Collapse
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("DropDown");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.BatonMode = BossRigCore.BatonMode.GoneOrThrown;
            p0.FrontArmMode = armless ? BossRigCore.ArmMode.DetachedGone : BossRigCore.ArmMode.RetractedClaw;
            p0.BackArmMode = armless ? BossRigCore.ArmMode.DetachedGone : BossRigCore.ArmMode.RetractedClaw;
            p0.HideEye = true;
            p0.BodyDy = -12f; p0.TorsoAngleDeg = -26f; p0.HeadAngleDeg = 18f;
            p0.PelvisAngleDeg = -8f;
            p0.FrontThighDeg = 52f; p0.FrontKneeBendDeg = -104f;
            p0.BackThighDeg = 20f; p0.BackKneeBendDeg = -98f;
            p0.FrontUpperArmDeg = 12f; p0.FrontForearmBendDeg = 18f;
            p0.BackUpperArmDeg = 20f; p0.BackForearmBendDeg = 14f;
            p0.StatusVfx = BossRigCore.StatusVfxMode.WreckSmoke;
            p0.StatusVfxScale = 0.85f;
            frames[0] = p0;

            // F2: Sagged Offline Kneel 1
            var p1 = p0;
            p1.Label = "Offline1";
            p1.BodyDy = -14f; p1.TorsoAngleDeg = -32f; p1.HeadAngleDeg = 22f;
            p1.StatusVfxOffset = new Vector2(0f, 3f);
            p1.StatusVfxScale = 1.0f;
            frames[1] = p1;

            // F3: Exhausted breath droop
            var p2 = p1;
            p2.Label = "Offline2";
            p2.BodyDy = -15f; p2.TorsoAngleDeg = -34f;
            p2.StatusVfxOffset = new Vector2(-1f, 5f);
            p2.StatusVfxScale = 0.90f;
            frames[2] = p2;

            // F4: Offline loop return
            var p3 = p1;
            p3.Label = "Offline3";
            p3.StatusVfx = BossRigCore.StatusVfxMode.None;
            frames[3] = p3;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildDeadPoses(bool armless)
        {
            // Final Execution when hit during Down: Reactor Core Overload -> MASSIVE Explosion -> Robot Shatters Into Pieces!
            var frames = new BossRigCore.BossFramePose[8];
            BossRigCore.ArmMode deadArmMode = armless ? BossRigCore.ArmMode.DetachedGone : BossRigCore.ArmMode.RetractedClaw;

            // F1: Critical Reactor Overload Flash (body jolts right before detonating!)
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("CoreOverload");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.BatonMode = BossRigCore.BatonMode.GoneOrThrown;
            p0.FrontArmMode = deadArmMode; p0.BackArmMode = deadArmMode;
            p0.BodyDy = -12f; p0.TorsoAngleDeg = -8f; p0.HeadAngleDeg = -14f;
            p0.FrontThighDeg = 50f; p0.FrontKneeBendDeg = -100f;
            p0.BackThighDeg = 18f; p0.BackKneeBendDeg = -96f;
            p0.FrontUpperArmDeg = -28f; p0.FrontForearmBendDeg = 20f;
            p0.BackUpperArmDeg = -22f; p0.BackForearmBendDeg = 26f;
            p0.StatusVfx = BossRigCore.StatusVfxMode.CoreDeathExplosion;
            p0.StatusVfxScale = 1.45f;
            frames[0] = p0;

            // F2: MASSIVE CORE DETONATION! Giant fireball engulfs body as parts begin tearing outward
            var p1 = BossRigCore.BossFramePose.CreateDefaultMelee("MegaBlast");
            p1.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p1.BatonMode = BossRigCore.BatonMode.GoneOrThrown;
            p1.FrontArmMode = deadArmMode; p1.BackArmMode = deadArmMode;
            p1.HideEye = true;
            p1.ExplodedShatterBody = true;
            p1.ShatterProgress = 0.22f;
            p1.SnapLowestToZero = false;
            frames[1] = p1;

            // F3: Torn Torso Halves, Head, Limbs & Scrap Shards Blast High Outward Across Air!
            var p2 = p1;
            p2.Label = "PiecesFlyOut";
            p2.ShatterProgress = 0.54f;
            p2.SnapLowestToZero = false;
            frames[2] = p2;

            // F4: Parts Slam Down onto Floor Amid Clearing Smoke & Blast Sparks
            var p3 = p1;
            p3.Label = "PiecesImpact";
            p3.ShatterProgress = 0.84f;
            p3.SnapLowestToZero = true;
            p3.StatusVfx = BossRigCore.StatusVfxMode.WreckSmoke;
            p3.StatusVfxOffset = new Vector2(-1f, 0f);
            p3.StatusVfxScale = 1.1f;
            frames[3] = p3;

            // F5: Scattered Shattered Debris 1 (smoking!)
            var p4 = p1;
            p4.Label = "Shattered1";
            p4.ShatterProgress = 1.0f;
            p4.SnapLowestToZero = true;
            p4.StatusVfx = BossRigCore.StatusVfxMode.WreckSmoke;
            p4.StatusVfxOffset = new Vector2(0f, 2f);
            p4.StatusVfxScale = 1.0f;
            frames[4] = p4;

            // F6: Scattered Shattered Debris 2 (rising smoke)
            var p5 = p4;
            p5.Label = "Shattered2";
            p5.StatusVfxOffset = new Vector2(-2f, 5f);
            p5.StatusVfxScale = 0.85f;
            frames[5] = p5;

            // F7: Scattered Shattered Debris 3 (fading smoke)
            var p6 = p4;
            p6.Label = "Shattered3";
            p6.StatusVfxOffset = new Vector2(1f, 7f);
            p6.StatusVfxScale = 0.60f;
            frames[6] = p6;

            // F8: Final Static Scattered Wreckage
            var p7 = p4;
            p7.Label = "ShatterRest";
            p7.StatusVfx = BossRigCore.StatusVfxMode.None;
            frames[7] = p7;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildBerserkMeleeRushPoses()
        {
            // HP 1 Berserk Melee Step 1: 3x 20m/s high-speed diagonal/horizontal lance rush!
            var frames = new BossRigCore.BossFramePose[6];

            // F1: Berserk Overdrive Telegraph (Crimson sparks + crouched charge)
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Tele");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = -18f; p0.HeadAngleDeg = 14f; p0.BodyDy = -5f;
            p0.FrontThighDeg = 34f; p0.FrontKneeBendDeg = -64f;
            p0.BackThighDeg = -28f; p0.BackKneeBendDeg = -34f;
            p0.FrontUpperArmDeg = -46f; p0.FrontForearmBendDeg = 22f; p0.BatonRelativeAngleDeg = -132f;
            p0.BackUpperArmDeg = 24f; p0.BackForearmBendDeg = 58f;
            p0.StatusVfx = BossRigCore.StatusVfxMode.BerserkCrimsonSpark;
            p0.StatusVfxScale = 1.1f;
            frames[0] = p0;

            // F2: Explosive Thruster Ignition -> Baton Forward Spear!
            var p1 = BossRigCore.BossFramePose.CreateDefaultMelee("Ignite");
            p1.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p1.SnapLowestToZero = false; p1.BodyDy = 2f;
            p1.TorsoAngleDeg = -24f; p1.HeadAngleDeg = 18f;
            p1.FrontThighDeg = 38f; p1.FrontKneeBendDeg = -50f;
            p1.BackThighDeg = -42f; p1.BackKneeBendDeg = -16f;
            p1.FrontUpperArmDeg = 64f; p1.FrontForearmBendDeg = 8f; p1.BatonRelativeAngleDeg = -146f;
            p1.BackUpperArmDeg = -36f; p1.BackForearmBendDeg = 40f;
            p1.BoosterFlame = true; p1.BoosterStrength = 1.45f;
            p1.MeleeVfx = BossRigCore.MeleeVfxMode.ChargeSpeedStreak;
            frames[1] = p1;

            // F3-F4: Supersonic Rush Glide (horizontal/diagonal dash!)
            var p2 = p1;
            p2.Label = "Rush1";
            p2.BodyDy = 4f;
            p2.BoosterStrength = 1.55f;
            p2.MeleeVfx = BossRigCore.MeleeVfxMode.SlashSweepOrange;
            p2.MeleeVfxScale = 0.9f;
            frames[2] = p2;

            var p3 = p2;
            p3.Label = "Rush2";
            p3.FrontThighDeg = -28f; p3.FrontKneeBendDeg = -24f;
            p3.BackThighDeg = 36f; p3.BackKneeBendDeg = -46f;
            p3.BodyDy = 3f;
            frames[3] = p3;

            // F5: Heavy Skid Brake
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("Brake");
            p4.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p4.TorsoAngleDeg = -12f; p4.HeadAngleDeg = 10f; p4.BodyDy = -3f;
            p4.FrontThighDeg = 32f; p4.FrontKneeBendDeg = -52f;
            p4.BackThighDeg = -22f; p4.BackKneeBendDeg = -28f;
            p4.FrontUpperArmDeg = 28f; p4.FrontForearmBendDeg = 22f; p4.BatonRelativeAngleDeg = -124f;
            p4.BackUpperArmDeg = -14f; p4.BackForearmBendDeg = 58f;
            p4.MeleeVfx = BossRigCore.MeleeVfxMode.ChargeSpeedStreak;
            frames[4] = p4;

            // F6: Coiled Ready for next rush/swing
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p5.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p5.BackUpperArmDeg = -6f; p5.BackForearmBendDeg = 68f;
            frames[5] = p5;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildBerserkMeleeSwingPoses()
        {
            // HP 1 Berserk Melee Step 2: Fierce horizontal advancing swing (intact shoulder <= 74 deg!)
            var frames = new BossRigCore.BossFramePose[7];

            // F1: Windup coiled back low
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("Coil");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = -14f; p0.HeadAngleDeg = 10f; p0.BodyDy = -4f;
            p0.FrontThighDeg = 28f; p0.FrontKneeBendDeg = -54f;
            p0.BackThighDeg = -24f; p0.BackKneeBendDeg = -32f;
            p0.FrontUpperArmDeg = -54f; p0.FrontForearmBendDeg = 20f; p0.BatonRelativeAngleDeg = -114f;
            p0.BackUpperArmDeg = 30f; p0.BackForearmBendDeg = 56f;
            p0.StatusVfx = BossRigCore.StatusVfxMode.BerserkCrimsonSpark;
            p0.StatusVfxScale = 0.85f;
            frames[0] = p0;

            // F2: Snaps forward whip
            var p1 = p0;
            p1.Label = "Whip";
            p1.FrontUpperArmDeg = -20f; p1.FrontForearmBendDeg = 14f;
            p1.BoosterFlame = true; p1.BoosterStrength = 0.9f;
            frames[1] = p1;

            // F3: Lunge Slash Cleave + Crimson/Orange Attached Trail!
            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("BerserkHit1");
            p2.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = -22f; p2.HeadAngleDeg = 16f; p2.BodyDy = -3f;
            p2.FrontThighDeg = 38f; p2.FrontKneeBendDeg = -52f;
            p2.BackThighDeg = -36f; p2.BackKneeBendDeg = -20f;
            p2.FrontUpperArmDeg = 72f; p2.FrontForearmBendDeg = 10f; p2.BatonRelativeAngleDeg = -142f;
            p2.BackUpperArmDeg = -36f; p2.BackForearmBendDeg = 42f;
            p2.MeleeVfx = BossRigCore.MeleeVfxMode.SlashSweepOrange;
            p2.MeleeVfxScale = 1.25f;
            frames[2] = p2;

            // F4: Extended Lunge Follow
            var p3 = p2;
            p3.Label = "BerserkHit2";
            p3.FrontUpperArmDeg = 76f; p3.FrontForearmBendDeg = 6f; p3.BatonRelativeAngleDeg = -128f;
            p3.MeleeVfxScale = 0.85f;
            frames[3] = p3;

            // F5: Heavy Step Recover
            var p4 = BossRigCore.BossFramePose.CreateDefaultMelee("Recover1");
            p4.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p4.TorsoAngleDeg = -14f; p4.HeadAngleDeg = 11f;
            p4.FrontUpperArmDeg = 24f; p4.FrontForearmBendDeg = 28f; p4.BatonRelativeAngleDeg = -118f;
            p4.BackUpperArmDeg = -12f; p4.BackForearmBendDeg = 60f;
            frames[4] = p4;

            // F6: Settle
            var p5 = p4;
            p5.Label = "Recover2";
            p5.FrontUpperArmDeg = -8f; p5.FrontForearmBendDeg = 34f; p5.BatonRelativeAngleDeg = -122f;
            frames[5] = p5;

            // F7: M_Ready
            var p6 = BossRigCore.BossFramePose.CreateDefaultMelee("M_Ready");
            p6.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p6.BackUpperArmDeg = -6f; p6.BackForearmBendDeg = 68f;
            frames[6] = p6;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildBerserkMeleeThrowPoses()
        {
            // HP 1 Berserk Melee Finale: Laser Lock (0.37s) -> Overhead Baton Hurl (GoneOrThrown) -> Weaponless Exhaust Slump!
            var frames = new BossRigCore.BossFramePose[8];

            // F1: Cock Baton high with elbow forward-bent (Shoulder <= 64 deg -> intact!) + Red Lock Spark!
            var p0 = BossRigCore.BossFramePose.CreateDefaultMelee("AimLock1");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = 6f; p0.HeadAngleDeg = -5f; p0.BodyDy = -2f;
            p0.FrontThighDeg = 28f; p0.FrontKneeBendDeg = -46f;
            p0.BackThighDeg = -24f; p0.BackKneeBendDeg = -30f;
            p0.FrontUpperArmDeg = 58f; p0.FrontForearmBendDeg = 58f; p0.BatonRelativeAngleDeg = -94f;
            p0.BackUpperArmDeg = 22f; p0.BackForearmBendDeg = 56f;
            p0.StatusVfx = BossRigCore.StatusVfxMode.BerserkCrimsonSpark;
            p0.StatusVfxScale = 0.85f;
            frames[0] = p0;

            // F2: Max Tension Overhead Cock
            var p1 = p0;
            p1.Label = "AimLock2";
            p1.TorsoAngleDeg = 12f; p1.HeadAngleDeg = -9f;
            p1.FrontUpperArmDeg = 66f; p1.FrontForearmBendDeg = 56f; p1.BatonRelativeAngleDeg = -88f;
            p1.StatusVfxScale = 1.1f;
            frames[1] = p1;

            // F3: Snap Whip Forward (last frame holding baton!)
            var p2 = BossRigCore.BossFramePose.CreateDefaultMelee("WhipThrow");
            p2.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p2.TorsoAngleDeg = -18f; p2.HeadAngleDeg = 14f; p2.BodyDy = -3f;
            p2.FrontThighDeg = 34f; p2.FrontKneeBendDeg = -50f;
            p2.FrontUpperArmDeg = 76f; p2.FrontForearmBendDeg = 12f; p2.BatonRelativeAngleDeg = -120f;
            p2.BackUpperArmDeg = -28f; p2.BackForearmBendDeg = 46f;
            p2.MeleeVfx = BossRigCore.MeleeVfxMode.SlashSweepOrange;
            p2.MeleeVfxScale = 1.0f;
            frames[2] = p2;

            // F4: RELEASE! Baton detaches forward (GoneOrThrown) + empty outstretched hand!
            var p3 = BossRigCore.BossFramePose.CreateDefaultMelee("Release");
            p3.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p3.BatonMode = BossRigCore.BatonMode.GoneOrThrown;
            p3.TorsoAngleDeg = -24f; p3.HeadAngleDeg = 18f; p3.BodyDy = -4f;
            p3.FrontThighDeg = 36f; p3.FrontKneeBendDeg = -54f;
            p3.FrontUpperArmDeg = 68f; p3.FrontForearmBendDeg = 0f;
            p3.BackUpperArmDeg = -32f; p3.BackForearmBendDeg = 40f;
            p3.StatusVfx = BossRigCore.StatusVfxMode.BerserkCrimsonSpark;
            p3.StatusVfxOffset = new Vector2(18f, 4f);
            p3.StatusVfxScale = 0.9f;
            frames[3] = p3;

            // F5: Follow-through empty hand drop
            var p4 = p3;
            p4.Label = "EmptyFollow";
            p4.StatusVfx = BossRigCore.StatusVfxMode.None;
            p4.FrontUpperArmDeg = 32f; p4.FrontForearmBendDeg = 14f;
            p4.DimEye = true;
            frames[4] = p4;

            // F6: Systems Failing -> Knees Buckle
            var p5 = BossRigCore.BossFramePose.CreateDefaultMelee("Buckle");
            p5.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p5.BatonMode = BossRigCore.BatonMode.GoneOrThrown;
            p5.BodyDy = -8f; p5.TorsoAngleDeg = -24f; p5.HeadAngleDeg = 18f;
            p5.FrontThighDeg = 42f; p5.FrontKneeBendDeg = -78f;
            p5.BackThighDeg = -10f; p5.BackKneeBendDeg = -64f;
            p5.FrontUpperArmDeg = 6f; p5.FrontForearmBendDeg = 22f;
            p5.BackUpperArmDeg = 8f; p5.BackForearmBendDeg = 20f;
            p5.DimEye = true;
            frames[5] = p5;

            // F7: Slump forward onto knees (bridges straight to Boss_Down!)
            var p6 = p5;
            p6.Label = "Slump1";
            p6.BodyDy = -12f; p6.TorsoAngleDeg = -28f;
            p6.HideEye = true;
            p6.StatusVfx = BossRigCore.StatusVfxMode.WreckSmoke;
            p6.StatusVfxScale = 0.85f;
            frames[6] = p6;

            var p7 = p6;
            p7.Label = "Slump2";
            p7.BodyDy = -14f; p7.TorsoAngleDeg = -32f;
            p7.FrontThighDeg = 52f; p7.FrontKneeBendDeg = -104f;
            p7.BackThighDeg = 20f; p7.BackKneeBendDeg = -98f;
            frames[7] = p7;

            return frames;
        }

        private static BossRigCore.BossFramePose[] BuildBerserkRangedBarragePoses()
        {
            // HP 1 Berserk Ranged: Relentless 3.4s Strafing + Dual-SMG Crimson Barrage!
            var frames = new BossRigCore.BossFramePose[6];

            for (int f = 0; f < 6; f++)
            {
                bool stepFwd = (f % 2 == 0);
                var p = BossRigCore.BossFramePose.CreateDefaultRanged($"Strafe{f + 1}");
                p.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
                p.BodyDy = (f % 3 == 0) ? -2f : -1f;
                p.TorsoAngleDeg = -14f + (stepFwd ? 2f : -2f);
                p.HeadAngleDeg = 12f;
                // Distinct twin-tier guns firing furiously BOTH at once!
                p.BackUpperArmDeg = 54f + (stepFwd ? 4f : -1f);
                p.BackForearmBendDeg = 46f;
                p.FrontUpperArmDeg = 12f + (stepFwd ? -1f : 5f);
                p.FrontForearmBendDeg = 80f;
                // Walking/strafing leg cycle
                p.FrontThighDeg = stepFwd ? 28f : -16f;
                p.FrontKneeBendDeg = stepFwd ? -42f : -18f;
                p.BackThighDeg = stepFwd ? -22f : 24f;
                p.BackKneeBendDeg = stepFwd ? -20f : -38f;
                p.BackMuzzleFlash = (f != 2);
                p.FrontMuzzleFlash = (f != 5);
                p.MuzzleFlashSize = (f % 2 == 0) ? 1.15f : 0.95f;
                p.RangedVfx = BossRigCore.RangedVfxMode.BarrelOverheatGlow;
                p.RangedVfxScale = 1.0f;
                if (f == 0 || f == 3)
                {
                    p.BoosterFlame = true; p.BoosterStrength = 0.7f;
                }
                frames[f] = p;
            }
            return frames;
        }

        private static void DeleteAssetIfExists(string relPath)
        {
            if (AssetDatabase.LoadAssetAtPath<Object>(relPath) != null)
            {
                AssetDatabase.DeleteAsset(relPath);
            }
        }

        private static BossRigCore.BossFramePose[] BuildBerserkRangedArmBlowoutPoses()
        {
            // HP 1 Berserk Ranged Finale: Both shoulder joints DETONATE & SHEAR OFF BOTH ARMS ->
            // Severed Left & Right SMG arms tumble to the ground while armless torso slumps into Boss_Ranged_Down!
            var frames = new BossRigCore.BossFramePose[6];

            // F1: Shoulder Joint Detonation! Both SMG arms violently jolt outward
            var p0 = BossRigCore.BossFramePose.CreateDefaultRanged("Blowout1");
            p0.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p0.TorsoAngleDeg = 14f; p0.HeadAngleDeg = -12f; p0.BodyDy = -1f;
            p0.FrontUpperArmDeg = -26f; p0.FrontForearmBendDeg = 42f;
            p0.BackUpperArmDeg = 64f; p0.BackForearmBendDeg = 32f;
            p0.DimEye = true;
            p0.StatusVfx = BossRigCore.StatusVfxMode.ArmBlowoutSparks;
            p0.StatusVfxScale = 1.3f;
            frames[0] = p0;

            // F2: BOTH ARMS SHEAR OFF! Charred shoulder stumps left on torso as both SMG arms fly out spinning!
            var p1 = BossRigCore.BossFramePose.CreateDefaultRanged("ArmsFlyOff");
            p1.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p1.FrontArmMode = BossRigCore.ArmMode.DetachedGone;
            p1.BackArmMode = BossRigCore.ArmMode.DetachedGone;
            p1.TorsoAngleDeg = 10f; p1.HeadAngleDeg = -8f; p1.BodyDy = -3f;
            p1.DimEye = true;
            p1.StatusVfx = BossRigCore.StatusVfxMode.DetachedArmsFalling;
            p1.StatusVfxScale = 0.28f; // t=0.28 progress falling off shoulders
            frames[1] = p1;

            // F3: Severed arms plummet toward floor while armless torso buckles forward!
            var p2 = p1;
            p2.Label = "ArmsDrop";
            p2.BodyDy = -8f; p2.TorsoAngleDeg = -18f; p2.HeadAngleDeg = 14f;
            p2.FrontThighDeg = 36f; p2.FrontKneeBendDeg = -70f;
            p2.BackThighDeg = -6f; p2.BackKneeBendDeg = -56f;
            p2.StatusVfx = BossRigCore.StatusVfxMode.DetachedArmsFalling;
            p2.StatusVfxScale = 0.72f;
            frames[2] = p2;

            // F4: Armless Knee Slump (Visor shuts off, shoulder stumps smoking!)
            var p3 = BossRigCore.BossFramePose.CreateDefaultRanged("Slump1");
            p3.ShieldMode = BossRigCore.ShieldMode.BrokenGone;
            p3.BatonMode = BossRigCore.BatonMode.GoneOrThrown;
            p3.FrontArmMode = BossRigCore.ArmMode.DetachedGone;
            p3.BackArmMode = BossRigCore.ArmMode.DetachedGone;
            p3.HideEye = true;
            p3.BodyDy = -12f; p3.TorsoAngleDeg = -26f; p3.HeadAngleDeg = 18f;
            p3.PelvisAngleDeg = -8f;
            p3.FrontThighDeg = 52f; p3.FrontKneeBendDeg = -104f;
            p3.BackThighDeg = 20f; p3.BackKneeBendDeg = -98f;
            p3.StatusVfx = BossRigCore.StatusVfxMode.WreckSmoke;
            p3.StatusVfxOffset = new Vector2(0f, 2f);
            p3.StatusVfxScale = 0.95f;
            frames[3] = p3;

            // F5-F6: Settle cleanly into armless Boss_Ranged_Down
            var p4 = p3;
            p4.Label = "Slump2";
            p4.BodyDy = -14f; p4.TorsoAngleDeg = -32f; p4.HeadAngleDeg = 22f;
            p4.StatusVfxOffset = new Vector2(-1f, 4f);
            p4.StatusVfxScale = 0.80f;
            frames[4] = p4;

            var p5 = p4;
            p5.Label = "ToDown";
            p5.StatusVfx = BossRigCore.StatusVfxMode.None;
            frames[5] = p5;

            return frames;
        }
    }
}
#endif
