using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class EnemyKnifeAttackBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 6;
        private const int SheetWidth = FrameSize * FrameCount; // 384
        private const float SheetPPU = 64f;

        private const int PreviewScale = 4;
        private const int PreviewWidth = SheetWidth * PreviewScale; // 1536
        private const int PreviewHeight = FrameSize * PreviewScale; // 256
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Knife/Parts";
        private const string SheetRelPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Attack.png";
        private const string PreviewRelPath = "Assets/Sprites/Enemies/Knife/preview_knife_attack_v3.png";

        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);        // #121014
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255);    // #141215
        private static readonly Color32 ColInnerTee = new Color32(30, 32, 38, 255);       // #1E2026
        private static readonly Color32 ColJacketDark = new Color32(51, 5, 10, 255);      // #33050A
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);     // #5E0F17
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);      // #851A24
        private static readonly Color32 ColBeltBase = new Color32(17, 19, 24, 255);       // #111318
        private static readonly Color32 ColSilverBuckle = new Color32(184, 196, 208, 255);// #B8C4D0
        private static readonly Color32 ColBladeMune = new Color32(92, 104, 120, 255);    // #5C6878
        private static readonly Color32 ColBladeSilver = new Color32(200, 212, 224, 255); // #C8D4E0
        private static readonly Color32 ColBladeWhite = new Color32(255, 255, 255, 255);  // #FFFFFF
        private static readonly Color32 ColSmearLight = new Color32(143, 163, 184, 255);  // #8FA3B8
        private static readonly Color32 ColSmearDark = new Color32(86, 101, 117, 255);    // #566575

        private enum PartFilter
        {
            All,
            OutlinesOnly,
            InteriorOnly
        }

        private enum TorsoYawMode
        {
            Open,       // F1: 2~3px charcoal inner tee
            MaxOpen,    // F2: 3px charcoal inner tee
            Closed,     // F3, F4: 1px inner tee edge + expanded 3-tier back/shoulder crimson shading
            Neutral     // F5, F6: 1~2px charcoal inner tee
        }

        private struct AttackFramePose
        {
            public string Label;
            public float PelvisX;
            public int PelvisY;
            public float TorsoPitchDeg; // (+) = forward (+X), (-) = backward coil (-X)
            public TorsoYawMode YawMode;
            public float RightShoulderAdvanceX;

            public float FrontThighDeg;
            public float FrontCalfDeg;
            public int FrontFootTargetMinY;

            public float BackThighDeg;
            public float BackCalfDeg;
            public int BackFootTargetMinY;

            public float RightUpperDeg;
            public float RightLowerDeg;
            public float KnifeDeg;
            public bool AddTelegraphGlint;
            public int ThrustSmearPx; // 0 = none, 4 = F3 peak smear, 2 = F4 hold smear

            public float LeftUpperDeg;
            public float LeftLowerDeg;
        }

        private static readonly string[] PartFileNames =
        {
            "01_Head.png",           // 0
            "02_Torso.png",          // 1
            "03_Pelvis.png",         // 2
            "04_Arm_R_Upper.png",    // 3
            "05_Arm_R_Lower.png",    // 4
            "06_Arm_L_Upper.png",    // 5
            "07_Arm_L_Lower.png",    // 6
            "08_Knife.png",          // 7
            "09_Leg_Front_Thigh.png",// 8
            "10_Leg_Front_Calf.png", // 9
            "11_Leg_Back_Thigh.png", // 10
            "12_Leg_Back_Calf.png"   // 11
        };

        // Local pivots inside the 12 aligned 32x32 PNGs
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(16.0f, 9.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(15.5f, 7.0f);
        private static readonly Vector2 TorsoLocalFrontShoulderBase = new Vector2(12.2f, 17.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(16.2f, 17.8f);
        private static readonly Vector2 TorsoLocalLeftShoulderMid = new Vector2(12.5f, 17.2f);
        private static readonly Vector2 TorsoLocalLeftShoulderBack = new Vector2(8.5f, 18.0f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(15.5f, 17.0f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(15.5f, 18.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(15.5f, 12.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(15.5f, 19.0f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(15.5f, 11.5f);
        private static readonly Vector2 KnifeLocalGrip = new Vector2(15.5f, 22.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(15.25f, 20.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(15.0f, 10.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(15.0f, 21.5f);

        [MenuItem("Tools/CROW/Bake Enemy Knife Attack (12 Aligned PNGs)")]
        public static void BakeFromMenu()
        {
            Debug.Log(Bake());
        }

        [MenuItem("Tools/CROW/Wire Enemy Knife Attack Clips & Animator")]
        public static void WireAttackClipsAndAnimatorFromMenu()
        {
            Debug.Log(WireAttackClipsAndAnimator());
        }

        public static string WireAttackClipsAndAnimator()
        {
            const string animDir = "Assets/Animations/Enemies/Knife";
            const string windupClipPath = animDir + "/Enemy_Knife_Windup.anim";
            const string attackClipPath = animDir + "/Enemy_Knife_Attack.anim";
            const string controllerPath = animDir + "/Enemy_Knife_Animator.controller";

            Sprite[] attackSprites = AssetDatabase.LoadAllAssetsAtPath(SheetRelPath)
                .OfType<Sprite>()
                .OrderBy(s => s.rect.x)
                .ToArray();

            if (attackSprites.Length < FrameCount)
                throw new InvalidOperationException($"Expected {FrameCount} sliced sprites in {SheetRelPath}, found {attackSprites.Length}.");

            AnimationClip windupClip = CreateOrUpdateSpriteClip(windupClipPath, "Enemy_Knife_Windup", 30f, new[]
            {
                (0.00f, attackSprites[0]), // F1: Wind-up Start
                (0.09f, attackSprites[1]), // F2: Telegraph Peak
                (0.22f, attackSprites[1])  // Hold until 0.22s windupDuration ends
            });

            AnimationClip attackClip = CreateOrUpdateSpriteClip(attackClipPath, "Enemy_Knife_Attack", 30f, new[]
            {
                (0.00f, attackSprites[2]), // F3: Active Thrust Peak + Smear (synced to MeleeHitbox enable)
                (0.07f, attackSprites[3]), // F4: Follow-through / Retraction Start
                (0.14f, attackSprites[4]), // F5: Recovery 1
                (0.20f, attackSprites[5]), // F6: Recovery 2
                (0.26f, attackSprites[5])  // Complete 0.26s attack sequence
            });

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
                throw new FileNotFoundException($"Missing AnimatorController at {controllerPath}");

            // Preserve existing controller GUID while rebuilding parameters & states cleanly
            for (int i = controller.parameters.Length - 1; i >= 0; i--)
                controller.RemoveParameter(i);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (var tr in sm.anyStateTransitions.ToArray())
                sm.RemoveAnyStateTransition(tr);
            foreach (var child in sm.states.ToArray())
                sm.RemoveState(child.state);

            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "MoveState",
                type = AnimatorControllerParameterType.Int,
                defaultInt = 0
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "CancelAttack",
                type = AnimatorControllerParameterType.Trigger
            });

            var idleClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{animDir}/Enemy_Knife_Idle.anim");
            var walkClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{animDir}/Enemy_Knife_Walk.anim");
            var runClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{animDir}/Enemy_Knife_Run.anim");

            AnimatorState idleState = sm.AddState("Enemy_Knife_Idle", new Vector3(280f, 0f, 0f));
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            AnimatorState walkState = sm.AddState("Enemy_Knife_Walk", new Vector3(280f, 80f, 0f));
            walkState.motion = walkClip;

            AnimatorState runState = sm.AddState("Enemy_Knife_Run", new Vector3(280f, 160f, 0f));
            runState.motion = runClip;

            AnimatorState windupState = sm.AddState("Enemy_Knife_Windup", new Vector3(560f, 40f, 0f));
            windupState.motion = windupClip;

            AnimatorState attackState = sm.AddState("Enemy_Knife_Attack", new Vector3(560f, 140f, 0f));
            attackState.motion = attackClip;

            void AddAnyTransition(AnimatorState target, int moveStateValue)
            {
                var tr = sm.AddAnyStateTransition(target);
                tr.hasExitTime = false;
                tr.duration = 0f;
                tr.canTransitionToSelf = false;
                tr.AddCondition(AnimatorConditionMode.Equals, moveStateValue, "MoveState");
            }

            AddAnyTransition(walkState, 1);
            AddAnyTransition(runState, 2);
            AddAnyTransition(windupState, 3);
            AddAnyTransition(attackState, 4);

            void AddImmediateIdleTransition(AnimatorState from, bool viaCancelTrigger)
            {
                var tr = from.AddTransition(idleState);
                tr.hasExitTime = false;
                tr.duration = 0f;
                if (viaCancelTrigger)
                    tr.AddCondition(AnimatorConditionMode.If, 0f, "CancelAttack");
                else
                    tr.AddCondition(AnimatorConditionMode.Equals, 0, "MoveState");
            }

            AddImmediateIdleTransition(walkState, false);
            AddImmediateIdleTransition(runState, false);
            AddImmediateIdleTransition(windupState, false);
            AddImmediateIdleTransition(windupState, true);
            AddImmediateIdleTransition(attackState, true);

            // Let Attack recovery (F5, F6) finish before settling into Idle when not moving or interrupted
            var attackRecoveryToIdle = attackState.AddTransition(idleState);
            attackRecoveryToIdle.hasExitTime = true;
            attackRecoveryToIdle.exitTime = 1f;
            attackRecoveryToIdle.hasFixedDuration = true;
            attackRecoveryToIdle.duration = 0f;
            attackRecoveryToIdle.AddCondition(AnimatorConditionMode.Equals, 0, "MoveState");

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            bool sceneDirty = SceneManager.GetActiveScene().isDirty;
            return $"Wired Enemy_Knife_Windup.anim (2 keys, 0.22s), Enemy_Knife_Attack.anim (4 frames, 0.26s), and Enemy_Knife_Animator.controller (Idle/Walk/Run/Windup/Attack) | SceneDirty={sceneDirty}";
        }

        private static AnimationClip CreateOrUpdateSpriteClip(
            string clipRelPath, string clipName, float sampleRate, (float time, Sprite sprite)[] keys)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipRelPath);
            bool isNew = clip == null;
            if (isNew)
                clip = new AnimationClip { name = clipName };

            clip.frameRate = sampleRate;
            var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            var keyframes = new ObjectReferenceKeyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe
                {
                    time = keys[i].time,
                    value = keys[i].sprite
                };
            }
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = false;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew)
                AssetDatabase.CreateAsset(clip, clipRelPath);
            else
                EditorUtility.SetDirty(clip);

            return clip;
        }

        public static string Bake()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string absPartsDir = Path.Combine(projectRoot, PartsRelDir);

            // Load strictly the 12 aligned PNGs from disk via File.ReadAllBytes
            Texture2D[] parts = new Texture2D[PartFileNames.Length];
            for (int i = 0; i < PartFileNames.Length; i++)
            {
                string absPath = Path.Combine(absPartsDir, PartFileNames[i]);
                if (!File.Exists(absPath))
                    throw new FileNotFoundException($"Missing aligned part PNG: {absPath}");
                parts[i] = LoadPngBytes(absPath);
            }

            try
            {
                AttackFramePose[] poses = BuildAttackPoses();
                Color32[][] framePixels = new Color32[FrameCount][];
                var metrics = new List<string>();

                for (int f = 0; f < FrameCount; f++)
                {
                    framePixels[f] = RenderAttackFrame(parts, poses[f]);
                    int minY = GetMinOpaqueY(framePixels[f]);
                    int maxY = GetMaxOpaqueY(framePixels[f]);
                    metrics.Add($"F{f + 1}:Y=[{minY}..{maxY}]");
                }

                var sheetTex = new Texture2D(SheetWidth, FrameSize, TextureFormat.RGBA32, false)
                {
                    filterMode = FilterMode.Point
                };
                Color32[] sheetPixels = new Color32[SheetWidth * FrameSize];
                for (int f = 0; f < FrameCount; f++)
                {
                    Color32[] fp = framePixels[f];
                    for (int y = 0; y < FrameSize; y++)
                        Array.Copy(fp, y * FrameSize, sheetPixels, y * SheetWidth + f * FrameSize, FrameSize);
                }
                sheetTex.SetPixels32(sheetPixels);
                sheetTex.Apply(false);

                string absSheetPath = Path.Combine(projectRoot, SheetRelPath);
                Directory.CreateDirectory(Path.GetDirectoryName(absSheetPath) ?? string.Empty);
                File.WriteAllBytes(absSheetPath, sheetTex.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(sheetTex);

                string absPreviewPath = Path.Combine(projectRoot, PreviewRelPath);
                BuildPreviewSheet(framePixels, poses, absPreviewPath);

                AssetDatabase.Refresh();
                ConfigureAndSliceAttackSheet(SheetRelPath);
                ConfigurePreviewImporter(PreviewRelPath);
                AssetDatabase.SaveAssets();

                bool sceneDirty = SceneManager.GetActiveScene().isDirty;
                return $"Baked Enemy_Knife_Attack.png (384x64) + preview_knife_attack_v3.png (1536x256) | {string.Join(", ", metrics)} | SceneDirty={sceneDirty}";
            }
            finally
            {
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != null) UnityEngine.Object.DestroyImmediate(parts[i]);
            }
        }

        private static AttackFramePose[] BuildAttackPoses()
        {
            return new[]
            {
                // F1: Wind-up Start (Pelvis X=23, Y=23, Torso -5 deg, Yaw Open, RightArm -35/+42, Knife +58, LeftArm +25/+85)
                new AttackFramePose
                {
                    Label = "F1",
                    PelvisX = 23f,
                    PelvisY = 23,
                    TorsoPitchDeg = -5f,
                    YawMode = TorsoYawMode.Open,
                    RightShoulderAdvanceX = -0.8f,
                    FrontThighDeg = 18f,
                    FrontCalfDeg = 5f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -22f,
                    BackCalfDeg = -15f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = -35f,
                    RightLowerDeg = 42f,
                    KnifeDeg = 58f,
                    AddTelegraphGlint = false,
                    ThrustSmearPx = 0,
                    LeftUpperDeg = 25f,
                    LeftLowerDeg = 85f
                },
                // F2: Telegraph Peak (Pelvis X=22, Y=22, Torso -8 deg, Yaw MaxOpen, Front foot lifted Y=2, RightArm -46/+52, Knife +66 clean tip)
                new AttackFramePose
                {
                    Label = "F2",
                    PelvisX = 22f,
                    PelvisY = 22,
                    TorsoPitchDeg = -8f,
                    YawMode = TorsoYawMode.MaxOpen,
                    RightShoulderAdvanceX = -1.2f,
                    FrontThighDeg = 32f,
                    FrontCalfDeg = -25f,
                    FrontFootTargetMinY = 2,
                    BackThighDeg = -28f,
                    BackCalfDeg = -22f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = -46f,
                    RightLowerDeg = 52f,
                    KnifeDeg = 66f,
                    AddTelegraphGlint = false,
                    ThrustSmearPx = 0,
                    LeftUpperDeg = 38f,
                    LeftLowerDeg = 95f
                },
                // F3: Active Thrust Peak (Pelvis X=26, Y=20, Torso +16 deg, Yaw Closed, RightShoulder +3px, Arm +68/+88, Knife +90 + detached 3px slate-blue smear, LeftArm -64/-12)
                new AttackFramePose
                {
                    Label = "F3",
                    PelvisX = 26f,
                    PelvisY = 20,
                    TorsoPitchDeg = 16f,
                    YawMode = TorsoYawMode.Closed,
                    RightShoulderAdvanceX = 3.0f,
                    FrontThighDeg = 46f,
                    FrontCalfDeg = 12f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -46f,
                    BackCalfDeg = -42f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = 68f,
                    RightLowerDeg = 88f,
                    KnifeDeg = 90f,
                    AddTelegraphGlint = false,
                    ThrustSmearPx = 3,
                    LeftUpperDeg = -64f,
                    LeftLowerDeg = -12f
                },
                // F4: Follow-through / Retraction Start (Pelvis X=26, Y=21, Torso +13 deg, Yaw Closed, RightShoulder +1px, Arm +52/+76, Knife +84, no smear, LeftArm -58/-6)
                new AttackFramePose
                {
                    Label = "F4",
                    PelvisX = 26f,
                    PelvisY = 21,
                    TorsoPitchDeg = 13f,
                    YawMode = TorsoYawMode.Closed,
                    RightShoulderAdvanceX = 1.0f,
                    FrontThighDeg = 46f,
                    FrontCalfDeg = 12f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -46f,
                    BackCalfDeg = -42f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = 52f,
                    RightLowerDeg = 76f,
                    KnifeDeg = 84f,
                    AddTelegraphGlint = false,
                    ThrustSmearPx = 0,
                    LeftUpperDeg = -58f,
                    LeftLowerDeg = -6f
                },
                // F5: Recovery 1 (Pelvis X=25, Y=22, Torso +8 deg, Yaw Neutral, Arm 0/+48, Knife +62, LeftArm -18/+55)
                new AttackFramePose
                {
                    Label = "F5",
                    PelvisX = 25f,
                    PelvisY = 22,
                    TorsoPitchDeg = 8f,
                    YawMode = TorsoYawMode.Neutral,
                    RightShoulderAdvanceX = -0.5f,
                    FrontThighDeg = 28f,
                    FrontCalfDeg = 8f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -26f,
                    BackCalfDeg = -18f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = 0f,
                    RightLowerDeg = 48f,
                    KnifeDeg = 62f,
                    AddTelegraphGlint = false,
                    ThrustSmearPx = 0,
                    LeftUpperDeg = -18f,
                    LeftLowerDeg = 55f
                },
                // F6: Recovery 2 / Combat Guard Return (Pelvis X=24, Y=23, Torso +4 deg, Yaw Neutral, Arm -14/+32, Knife +45, LeftArm +4/+62)
                new AttackFramePose
                {
                    Label = "F6",
                    PelvisX = 24f,
                    PelvisY = 23,
                    TorsoPitchDeg = 4f,
                    YawMode = TorsoYawMode.Neutral,
                    RightShoulderAdvanceX = 0.0f,
                    FrontThighDeg = 16f,
                    FrontCalfDeg = 4f,
                    FrontFootTargetMinY = 0,
                    BackThighDeg = -16f,
                    BackCalfDeg = -12f,
                    BackFootTargetMinY = 0,
                    RightUpperDeg = -14f,
                    RightLowerDeg = 32f,
                    KnifeDeg = 45f,
                    AddTelegraphGlint = false,
                    ThrustSmearPx = 0,
                    LeftUpperDeg = 4f,
                    LeftLowerDeg = 62f
                }
            };
        }

        private static Color32[] RenderAttackFrame(Texture2D[] parts, AttackFramePose pose)
        {
            float pelvisCenterX = pose.PelvisX;
            int beltY = pose.PelvisY;
            int hemY = beltY + 1;
            float torsoCCWDeg = -pose.TorsoPitchDeg; // (+) forward pitch = negative CCW rotation for upward torso

            Vector2 waistWorld = new Vector2(pelvisCenterX, hemY);

            Vector2 frontShoulderLocal = TorsoLocalFrontShoulderBase + new Vector2(pose.RightShoulderAdvanceX, 0f);
            Vector2 frontShoulderWorld = TransformLocalToWorld(frontShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            Vector2 leftShoulderLocal = pose.LeftUpperDeg >= 20f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg <= -40f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 backShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            // 1) Render Front Leg (09/10) & Back Leg (11/12) with padded Y to prevent any negative Y clipping before grounding
            const int padY = 6;
            Vector2 frontHipPadded = new Vector2(pelvisCenterX + 1.0f, beltY - 0.5f + padY);
            Vector2 backHipPadded = new Vector2(pelvisCenterX - 1.0f, beltY - 0.5f + padY);

            Color32[] frontLegBuf = RenderTwoSegmentLimb(
                parts[8], ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg,
                parts[9], CalfLocalKnee, pose.FrontCalfDeg, frontHipPadded);
            Color32[] backLegBuf = RenderTwoSegmentLimb(
                parts[10], ThighLocalHip, ThighLocalKnee, pose.BackThighDeg,
                parts[11], CalfLocalKnee, pose.BackCalfDeg, backHipPadded);

            if (pose.FrontFootTargetMinY == 0)
                FlattenBootSoleBottom(frontLegBuf);
            if (pose.BackFootTargetMinY == 0)
                FlattenBootSoleBottom(backLegBuf);

            int frontMinPadded = GetMinOpaqueY(frontLegBuf);
            if (frontMinPadded < FrameSize)
                ShiftBufferY(frontLegBuf, pose.FrontFootTargetMinY - frontMinPadded);

            int backMinPadded = GetMinOpaqueY(backLegBuf);
            if (backMinPadded < FrameSize)
                ShiftBufferY(backLegBuf, pose.BackFootTargetMinY - backMinPadded);

            // 2) Render Torso (02_Torso) with Pitch + Ribcage Yaw clothing detail baking + closed 1px dark hem
            Color32[] torsoBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(torsoBuf, parts[1], TorsoLocalWaist, waistWorld, torsoCCWDeg, PartFilter.All);
            BakeTorsoPitchYawDetails(torsoBuf, pose, hemY, out int collarBaseLx, out int bodyTopY);

            // 3) Render Pelvis (03_Pelvis) & front-center 2px silver belt buckle (#B8C4D0)
            Color32[] pelvisBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(pelvisBuf, parts[2], PelvisLocalBelt, new Vector2(pelvisCenterX, beltY), 0f, PartFilter.All);
            BakePelvisBeltAndFrontBuckle(pelvisBuf, beltY, torsoBuf, hemY);

            // 4) Unrotated 0-deg Head (01_Head) tucked 1px overlapping right in front of tilted stand-up collar
            Color32[] headBuf = new Color32[FrameSize * FrameSize];
            GetOpaqueBounds(parts[0], out _, out int headMinY, out _, out _);
            int headTargetCenterX = collarBaseLx + 5;
            int headOx = Mathf.RoundToInt(headTargetCenterX - HeadLocalBottomCenter.x);
            int headOy = bodyTopY - headMinY; // 1px overlap with bodyTopY & stand-up collar
            StampUnrotatedPartExact(headBuf, parts[0], headOx, headOy);

            // 5) Left Arm (06/07 Back) & Right Arm (04/05 Front with unbroken 1px separation outline & 3-tier shading)
            // In F3/F4 back recoil (LeftUpperDeg <= -40), fold the lower arm inward (+20/+22 deg) from the raised upper-back elbow
            // so the upper/lower segments form a sharp '<' elbow silhouette behind the upper back rather than dangling vertically.
            float effectiveLeftLowerDeg = (pose.LeftUpperDeg <= -40f && pose.LeftLowerDeg < 0f)
                ? (32f + pose.LeftLowerDeg) // F3 (-12 -> +20), F4 (-6 -> +26)
                : pose.LeftLowerDeg;

            Color32[] leftArmBuf = RenderTwoSegmentLimb(
                parts[5], ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg,
                parts[6], ArmLoLocalElbow, effectiveLeftLowerDeg, backShoulderWorld);
            FillInteriorOnePixelHoles(leftArmBuf);
            if (pose.LeftUpperDeg <= -40f)
            {
                Vector2 leftElbowWorld = backShoulderWorld + RotateVector(ArmUpLocalElbow - ArmUpLocalShoulder, pose.LeftUpperDeg);
                Vector2 leftHandWorld = leftElbowWorld + RotateVector(ArmLoLocalHand - ArmLoLocalElbow, effectiveLeftLowerDeg);
                RepairBackLeftElbowContour(leftArmBuf, backShoulderWorld, leftElbowWorld, leftHandWorld);
            }
            else
            {
                RepairExposedCharacterOutline(leftArmBuf, headStartRow: FrameSize);
            }

            if (Mathf.Abs(pose.LeftUpperDeg) <= 20f)
                TrimLeftArmOutsideTorso(leftArmBuf, torsoBuf);

            Vector2 rightElbowWorld = frontShoulderWorld + RotateVector(ArmUpLocalElbow - ArmUpLocalShoulder, pose.RightUpperDeg);
            Vector2 rightHandWorld = rightElbowWorld + RotateVector(ArmLoLocalHand - ArmLoLocalElbow, pose.RightLowerDeg);

            Color32[] rightArmBuf = RenderTwoSegmentLimb(
                parts[3], ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg,
                parts[4], ArmLoLocalElbow, pose.RightLowerDeg, frontShoulderWorld);
            FillInteriorOnePixelHoles(rightArmBuf);
            BakeFrontRightArmVolumeAndOutline(rightArmBuf, frontShoulderWorld, rightElbowWorld, rightHandWorld);

            // 6) Straight Knife (08_Knife)
            Color32[] knifeBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedKnifeWithEffects(knifeBuf, parts[7], KnifeLocalGrip, rightHandWorld, pose.KnifeDeg,
                pose.AddTelegraphGlint, pose.ThrustSmearPx);

            // 7) Layer composition
            Color32[] bodyCanvas = new Color32[FrameSize * FrameSize];
            AlphaComposite(bodyCanvas, backLegBuf);
            AlphaComposite(bodyCanvas, frontLegBuf);
            AlphaComposite(bodyCanvas, pelvisBuf);
            FillInteriorOnePixelHoles(bodyCanvas);
            RepairExposedCharacterOutline(bodyCanvas, headStartRow: hemY);
            AlphaComposite(bodyCanvas, torsoBuf);

            Color32[] fullCanvas = new Color32[FrameSize * FrameSize];
            AlphaComposite(fullCanvas, leftArmBuf);
            AlphaComposite(fullCanvas, bodyCanvas);
            AlphaComposite(fullCanvas, headBuf);
            RestoreCollarTipBehindHead(fullCanvas, torsoBuf, bodyTopY, collarBaseLx);
            AlphaComposite(fullCanvas, rightArmBuf);
            if (pose.YawMode == TorsoYawMode.Neutral)
                EnsureNeutralFrontBlousonPlacketVisible(fullCanvas, torsoBuf, hemY, bodyTopY, rightHandWorld);
            EnsureFrontBeltBuckleVisible(fullCanvas, beltY, torsoBuf, hemY);

            Color32[] finalFrame = (Color32[])fullCanvas.Clone();
            AlphaComposite(finalFrame, knifeBuf);
            BlitRightFistOverGrip(finalFrame, rightArmBuf, rightHandWorld);
            if (pose.YawMode == TorsoYawMode.Neutral)
                EnsureNeutralFrontBlousonPlacketVisible(finalFrame, torsoBuf, hemY, bodyTopY, rightHandWorld);
            EnsureFrontBeltBuckleVisible(finalFrame, beltY, torsoBuf, hemY);

            // 8) Final step: after all part composition and 1px outline passes complete,
            // flatten any residual 1px sole spike and align lowest opaque pixel strictly to Y = 0
            FlattenFinalFrameBootSoles(finalFrame);
            int finalMinY = GetMinOpaqueY(finalFrame);
            if (finalMinY < FrameSize && finalMinY != 0)
                ShiftBufferY(finalFrame, -finalMinY);

            return finalFrame;
        }

        private static Color32[] RenderTwoSegmentLimb(
            Texture2D upperTex, Vector2 upperPivotA, Vector2 upperPivotB, float upperDeg,
            Texture2D lowerTex, Vector2 lowerPivotA, float lowerDeg, Vector2 rootWorld)
        {
            Color32[] buf = new Color32[FrameSize * FrameSize];
            Vector2 midJointWorld = rootWorld + RotateVector(upperPivotB - upperPivotA, upperDeg);

            BlitRotatedPart(buf, lowerTex, lowerPivotA, midJointWorld, lowerDeg, PartFilter.OutlinesOnly);
            BlitRotatedPart(buf, upperTex, upperPivotA, rootWorld, upperDeg, PartFilter.OutlinesOnly);
            BlitRotatedPart(buf, lowerTex, lowerPivotA, midJointWorld, lowerDeg, PartFilter.InteriorOnly);
            BlitRotatedPart(buf, upperTex, upperPivotA, rootWorld, upperDeg, PartFilter.InteriorOnly);

            return buf;
        }

        private static void BlitRotatedPart(
            Color32[] dst, Texture2D src, Vector2 localPivot, Vector2 worldPivot, float degCCW, PartFilter filter)
        {
            int w = src.width;
            int h = src.height;
            Color32[] srcPx = src.GetPixels32();

            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);

            for (int dy = 0; dy < FrameSize; dy++)
            {
                float wy = (dy + 0.5f) - worldPivot.y;
                for (int dx = 0; dx < FrameSize; dx++)
                {
                    float wx = (dx + 0.5f) - worldPivot.x;

                    float lx = wx * cos + wy * sin + localPivot.x;
                    float ly = -wx * sin + wy * cos + localPivot.y;

                    int sx = Mathf.FloorToInt(lx);
                    int sy = Mathf.FloorToInt(ly);
                    if (sx < 0 || sx >= w || sy < 0 || sy >= h)
                        continue;

                    Color32 col = srcPx[sy * w + sx];
                    if (col.a <= 10)
                        continue;

                    bool isOutline = IsExactOutlineColor(col);
                    if (filter == PartFilter.OutlinesOnly && !isOutline) continue;
                    if (filter == PartFilter.InteriorOnly && isOutline) continue;

                    col.a = 255;
                    dst[dy * FrameSize + dx] = col;
                }
            }
        }

        private static void StampUnrotatedPartExact(Color32[] dst, Texture2D src, int ox, int oy)
        {
            int w = src.width;
            int h = src.height;
            Color32[] px = src.GetPixels32();
            for (int sy = 0; sy < h; sy++)
            {
                int dy = sy + oy;
                if (dy < 0 || dy >= FrameSize) continue;
                for (int sx = 0; sx < w; sx++)
                {
                    int dx = sx + ox;
                    if (dx < 0 || dx >= FrameSize) continue;
                    Color32 col = px[sy * w + sx];
                    if (col.a > 10)
                    {
                        col.a = 255;
                        dst[dy * FrameSize + dx] = col;
                    }
                }
            }
        }

        private static void BakeTorsoPitchYawDetails(
            Color32[] torsoBuf, AttackFramePose pose, int hemY, out int collarBaseLx, out int bodyTopY)
        {
            FillInteriorOnePixelHoles(torsoBuf);

            // Clear any rotated pixels dipping below the closed blouson hem row (hemY)
            for (int y = 0; y < hemY; y++)
                for (int x = 0; x < FrameSize; x++)
                    torsoBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);

            int[] leftX = new int[FrameSize];
            int[] rightX = new int[FrameSize];
            for (int y = 0; y < FrameSize; y++)
            {
                leftX[y] = FrameSize;
                rightX[y] = -1;
                for (int x = 0; x < FrameSize; x++)
                {
                    if (torsoBuf[y * FrameSize + x].a > 10)
                    {
                        if (x < leftX[y]) leftX[y] = x;
                        if (x > rightX[y]) rightX[y] = x;
                    }
                }
            }

            bodyTopY = Mathf.Min(FrameSize - 4, hemY + 13);

            // Smooth back and front torso contours to eliminate 1px rotation stairstep glitches
            for (int y = hemY + 1; y < bodyTopY; y++)
            {
                if (leftX[y] >= FrameSize || leftX[y - 1] >= FrameSize || leftX[y + 1] >= FrameSize) continue;
                if (leftX[y] < leftX[y - 1] && leftX[y] < leftX[y + 1])
                    leftX[y] = leftX[y - 1];
                if (leftX[y] > leftX[y - 1] && leftX[y] > leftX[y + 1])
                    leftX[y] = leftX[y - 1];

                if (rightX[y] > rightX[y - 1] && rightX[y] > rightX[y + 1])
                    rightX[y] = rightX[y - 1];
                if (rightX[y] < rightX[y - 1] && rightX[y] < rightX[y + 1])
                    rightX[y] = rightX[y - 1];
            }

            // In Neutral recovery frames (F5, F6), maintain a clean front chest contour with room for the
            // 1px center charcoal inner tee + 2px red blouson front lapel (#851A24 + #5E0F17) + 1px dark outline (#141215)
            if (pose.YawMode == TorsoYawMode.Neutral)
            {
                int targetNeutralRx = Mathf.RoundToInt(pose.PelvisX + 3.0f);
                for (int y = hemY; y <= bodyTopY; y++)
                {
                    int dy = y - hemY;
                    rightX[y] = (dy >= 12) ? (targetNeutralRx - 1) : targetNeutralRx;
                }
            }

            for (int y = hemY; y <= bodyTopY; y++)
            {
                if (leftX[y] >= FrameSize || rightX[y] < leftX[y]) continue;

                for (int x = 0; x < FrameSize; x++)
                    if (x < leftX[y] || x > rightX[y])
                        torsoBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);

                int lx = leftX[y];
                int rx = rightX[y];
                int dy = y - hemY;

                // Closed 1px dark bottom hem (#141215) at y == hemY
                if (dy == 0)
                {
                    for (int x = lx; x <= rx; x++)
                        torsoBuf[y * FrameSize + x] = ColSeamOutline;
                    continue;
                }

                torsoBuf[y * FrameSize + lx] = ColSeamOutline;
                torsoBuf[y * FrameSize + rx] = ColSeamOutline;

                switch (pose.YawMode)
                {
                    case TorsoYawMode.MaxOpen:
                    case TorsoYawMode.Open:
                    {
                        int teeW = (pose.YawMode == TorsoYawMode.MaxOpen)
                            ? ((dy >= 3 && dy <= 12) ? 3 : 2)
                            : ((dy >= 5 && dy <= 11) ? 3 : 2);
                        int teeLeft = Mathf.Max(lx + 3, rx - teeW);
                        int seamX = teeLeft - 1;

                        for (int x = lx + 1; x < rx; x++)
                        {
                            Color32 c;
                            if (x >= teeLeft)
                                c = ColInnerTee;
                            else if (x == seamX)
                                c = ColSeamOutline;
                            else if (x == seamX - 1 || (dy >= 7 && x == seamX - 2))
                                c = dy >= 4 ? ColJacketHi : ColJacketBase;
                            else if (x == lx + 1 || dy == 1)
                                c = ColJacketDark;
                            else
                                c = ColJacketBase;

                            torsoBuf[y * FrameSize + x] = c;
                        }
                        break;
                    }

                    case TorsoYawMode.Neutral:
                    {
                        // F5, F6: 1px vertical charcoal inner tee (#1E2026) at center of chest,
                        // followed in front by 2px red blouson front lapel (#851A24 highlight 1px + #5E0F17 base 1px)
                        // and 1px outer dark outline (#141215 at x == rx).
                        int lapelBaseX = rx - 1;
                        int lapelHiX = rx - 2;
                        int teeX = rx - 3;

                        for (int x = lx + 1; x < rx; x++)
                        {
                            Color32 c;
                            if (x == lapelBaseX)
                                c = ColJacketBase;
                            else if (x == lapelHiX)
                                c = (dy >= 2) ? ColJacketHi : ColJacketBase;
                            else if (x == teeX)
                                c = ColInnerTee;
                            else if (x == lx + 1 || dy <= 2)
                                c = ColJacketDark;
                            else if (dy >= 8 && x >= lx + 2)
                                c = ColJacketHi;
                            else
                                c = ColJacketBase;

                            torsoBuf[y * FrameSize + x] = c;
                        }
                        break;
                    }

                    case TorsoYawMode.Closed:
                    {
                        // 1px charcoal inner tee edge inside front outline + expanded 3-tier back/shoulder crimson shading
                        int teeX = rx - 1;
                        int seamX = rx - 2;

                        for (int x = lx + 1; x < rx; x++)
                        {
                            Color32 c;
                            if (x == teeX && dy <= 12)
                                c = ColInnerTee;
                            else if (x == seamX)
                                c = ColJacketDark;
                            else if (dy >= 8)
                                c = (x == lx + 1) ? ColJacketBase : ColJacketHi;
                            else if (dy >= 4)
                                c = (x == lx + 1 && dy <= 5) ? ColJacketDark : ColJacketBase;
                            else
                                c = ColJacketDark;

                            torsoBuf[y * FrameSize + x] = c;
                        }
                        break;
                    }
                }
            }

            // Stand-up collar (세운 깃) at top-back of torso
            collarBaseLx = leftX[bodyTopY] < FrameSize
                ? leftX[bodyTopY]
                : Mathf.RoundToInt(pose.PelvisX - 2f);

            for (int cy = bodyTopY + 1; cy <= bodyTopY + 3 && cy < FrameSize; cy++)
                for (int x = 0; x < FrameSize; x++)
                    torsoBuf[cy * FrameSize + x] = new Color32(0, 0, 0, 0);

            int cY1 = bodyTopY + 1;
            int cY2 = bodyTopY + 2;
            if (cY2 < FrameSize)
            {
                torsoBuf[cY1 * FrameSize + collarBaseLx] = ColSeamOutline;
                torsoBuf[cY1 * FrameSize + (collarBaseLx + 1)] = ColJacketDark;
                torsoBuf[cY1 * FrameSize + (collarBaseLx + 2)] = ColJacketHi;
                torsoBuf[cY1 * FrameSize + (collarBaseLx + 3)] = ColSeamOutline;

                torsoBuf[cY2 * FrameSize + collarBaseLx] = ColSeamOutline;
                torsoBuf[cY2 * FrameSize + (collarBaseLx + 1)] = ColSeamOutline;
                torsoBuf[cY2 * FrameSize + (collarBaseLx + 2)] = ColSeamOutline;
            }
        }

        private static void RestoreCollarTipBehindHead(Color32[] dst, Color32[] torsoBuf, int bodyTopY, int collarBaseLx)
        {
            for (int y = bodyTopY; y <= bodyTopY + 2 && y < FrameSize; y++)
            {
                for (int x = Mathf.Max(0, collarBaseLx); x <= Mathf.Min(FrameSize - 1, collarBaseLx + 3); x++)
                {
                    Color32 tc = torsoBuf[y * FrameSize + x];
                    if (tc.a > 10)
                        dst[y * FrameSize + x] = tc;
                }
            }
        }

        private static void BakePelvisBeltAndFrontBuckle(Color32[] dst, int beltY, Color32[] torsoBuf, int hemY)
        {
            if (beltY < 0 || beltY >= FrameSize || hemY < 0 || hemY >= FrameSize) return;

            int lx = FrameSize, rx = -1;
            for (int x = 0; x < FrameSize; x++)
            {
                if (torsoBuf[hemY * FrameSize + x].a > 10)
                {
                    if (x < lx) lx = x;
                    if (x > rx) rx = x;
                }
            }
            if (lx >= FrameSize || rx < lx) return;

            for (int y = Mathf.Max(0, beltY - 4); y <= beltY; y++)
            {
                int minAllowedX = (y == beltY) ? lx : (lx - 1);
                for (int x = 0; x < FrameSize; x++)
                {
                    if (x < minAllowedX || x > rx)
                        dst[y * FrameSize + x] = new Color32(0, 0, 0, 0);
                }
                if (y < beltY && dst[y * FrameSize + minAllowedX].a > 10)
                    dst[y * FrameSize + minAllowedX] = ColSeamOutline;
            }

            dst[beltY * FrameSize + lx] = ColSeamOutline;
            dst[beltY * FrameSize + rx] = ColSeamOutline;
            int buckleX1 = rx - 3;
            int buckleX2 = rx - 2;
            for (int x = lx + 1; x < rx; x++)
            {
                dst[beltY * FrameSize + x] = (x == buckleX1 || x == buckleX2) ? ColSilverBuckle : ColBeltBase;
            }
        }

        private static void EnsureFrontBeltBuckleVisible(Color32[] dst, int beltY, Color32[] torsoBuf, int hemY)
        {
            int lx = FrameSize, rx = -1;
            for (int x = 0; x < FrameSize; x++)
            {
                if (torsoBuf[hemY * FrameSize + x].a > 10)
                {
                    if (x < lx) lx = x;
                    if (x > rx) rx = x;
                }
            }
            if (lx >= FrameSize || rx < lx) return;

            int buckleX1 = rx - 3;
            int buckleX2 = rx - 2;
            dst[beltY * FrameSize + buckleX1] = ColSilverBuckle;
            dst[beltY * FrameSize + buckleX2] = ColSilverBuckle;
            if (buckleX1 - 1 > lx)
                dst[beltY * FrameSize + (buckleX1 - 1)] = ColBeltBase;
        }

        private static void EnsureNeutralFrontBlousonPlacketVisible(
            Color32[] dst, Color32[] torsoBuf, int hemY, int bodyTopY, Vector2 rightHandWorld)
        {
            int handClearY = Mathf.Max(hemY + 3, Mathf.RoundToInt(rightHandWorld.y) + 3);
            for (int y = handClearY; y <= bodyTopY - 1; y++)
            {
                int rx = -1;
                for (int x = 0; x < FrameSize; x++)
                    if (torsoBuf[y * FrameSize + x].a > 10 && x > rx)
                        rx = x;
                if (rx < 4) continue;

                dst[y * FrameSize + rx] = ColSeamOutline;
                dst[y * FrameSize + (rx - 1)] = ColJacketBase;
                dst[y * FrameSize + (rx - 2)] = ColJacketHi;
                dst[y * FrameSize + (rx - 3)] = ColInnerTee;
            }
        }

        private static void RepairBackLeftElbowContour(
            Color32[] leftArmBuf, Vector2 shoulderWorld, Vector2 elbowWorld, Vector2 handWorld)
        {
            // Fill the 1px inner-elbow concavity/notch with sleeve pixels (#5E0F17 / #33050A)
            int minX = Mathf.Max(1, Mathf.FloorToInt(elbowWorld.x) - 2);
            int maxX = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(elbowWorld.x) + 3);
            int minY = Mathf.Max(1, Mathf.FloorToInt(elbowWorld.y) - 3);
            int maxY = Mathf.Min(FrameSize - 2, Mathf.CeilToInt(elbowWorld.y) + 3);

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Vector2 pt = new Vector2(x + 0.5f, y + 0.5f);
                    float dUpper = DistancePointToSegment(pt, shoulderWorld, elbowWorld);
                    float dLower = DistancePointToSegment(pt, elbowWorld, handWorld);
                    float dMin = Mathf.Min(dUpper, dLower);

                    bool isInnerCornerBridge =
                        (x >= Mathf.RoundToInt(elbowWorld.x) && x <= Mathf.RoundToInt(elbowWorld.x) + 2) &&
                        (y >= Mathf.RoundToInt(elbowWorld.y) - 1 && y <= Mathf.RoundToInt(elbowWorld.y) + 1) &&
                        dMin <= 1.85f;

                    if (dMin <= 1.35f || isInnerCornerBridge)
                    {
                        Color32 cur = leftArmBuf[y * FrameSize + x];
                        if (cur.a <= 10 || IsExactOutlineColor(cur))
                        {
                            leftArmBuf[y * FrameSize + x] = (y >= elbowWorld.y) ? ColJacketBase : ColJacketDark;
                        }
                    }
                }
            }

            // Re-wrap all non-outline left arm pixels with an unbroken 8-connected 1px #141215 outline
            for (int i = 0; i < leftArmBuf.Length; i++)
            {
                if (leftArmBuf[i].a > 10 && IsExactOutlineColor(leftArmBuf[i]))
                    leftArmBuf[i] = new Color32(0, 0, 0, 0);
            }

            Color32[] copy = (Color32[])leftArmBuf.Clone();
            int[] dx8 = { -1, 1, 0, 0, -1, 1, -1, 1 };
            int[] dy8 = { 0, 0, -1, 1, -1, -1, 1, 1 };
            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        Color32 nc = copy[(y + dy8[k]) * FrameSize + (x + dx8[k])];
                        if (nc.a > 10 && !IsExactOutlineColor(nc))
                        {
                            leftArmBuf[y * FrameSize + x] = ColSeamOutline;
                            break;
                        }
                    }
                }
            }
        }

        private static float DistancePointToSegment(Vector2 p, Vector2 a, Vector2 b)
        {
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 1e-5f) return Vector2.Distance(p, a);
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq);
            return Vector2.Distance(p, a + t * ab);
        }

        private static void FlattenBootSoleBottom(Color32[] legBuf)
        {
            int minY = GetMinOpaqueY(legBuf);
            if (minY >= FrameSize - 2) return;

            int countMin = CountOpaqueInRow(legBuf, minY);
            int countNext = CountOpaqueInRow(legBuf, minY + 1);
            if (countMin <= 3 && countNext >= countMin + 2)
            {
                for (int x = 0; x < FrameSize; x++)
                {
                    if (legBuf[minY * FrameSize + x].a > 10)
                    {
                        legBuf[minY * FrameSize + x] = new Color32(0, 0, 0, 0);
                        if (legBuf[(minY + 1) * FrameSize + x].a > 10)
                            legBuf[(minY + 1) * FrameSize + x] = ColOutline;
                    }
                }
            }
        }

        private static void FlattenFinalFrameBootSoles(Color32[] frameBuf)
        {
            int minY = GetMinOpaqueY(frameBuf);
            if (minY >= FrameSize - 2) return;

            // Inspect each horizontal connected run on row minY; if a run is only 1~2px wide while row minY+1 above it is wider,
            // trim that 1px downward spike so the boot sole sits completely flat on Y=0.
            int x = 0;
            while (x < FrameSize)
            {
                if (frameBuf[minY * FrameSize + x].a <= 10)
                {
                    x++;
                    continue;
                }
                int runStart = x;
                while (x < FrameSize && frameBuf[minY * FrameSize + x].a > 10)
                    x++;
                int runLen = x - runStart;

                int aboveCount = 0;
                for (int ax = Mathf.Max(0, runStart - 2); ax <= Mathf.Min(FrameSize - 1, x + 1); ax++)
                    if (frameBuf[(minY + 1) * FrameSize + ax].a > 10)
                        aboveCount++;

                if (runLen <= 3 && aboveCount >= runLen + 2)
                {
                    for (int rx = runStart; rx < x; rx++)
                    {
                        frameBuf[minY * FrameSize + rx] = new Color32(0, 0, 0, 0);
                        if (frameBuf[(minY + 1) * FrameSize + rx].a > 10)
                            frameBuf[(minY + 1) * FrameSize + rx] = ColOutline;
                    }
                }
            }
        }

        private static int CountOpaqueInRow(Color32[] buf, int y)
        {
            if (y < 0 || y >= FrameSize) return 0;
            int count = 0;
            for (int x = 0; x < FrameSize; x++)
                if (buf[y * FrameSize + x].a > 10)
                    count++;
            return count;
        }

        private static void TrimLeftArmOutsideTorso(Color32[] leftArmBuf, Color32[] torsoBuf)
        {
            for (int y = 0; y < FrameSize; y++)
            {
                int torsoLx = FrameSize;
                int torsoRx = -1;
                for (int x = 0; x < FrameSize; x++)
                {
                    if (torsoBuf[y * FrameSize + x].a > 10)
                    {
                        if (x < torsoLx) torsoLx = x;
                        if (x > torsoRx) torsoRx = x;
                    }
                }

                for (int x = 0; x < FrameSize; x++)
                {
                    if (torsoRx < torsoLx || x < torsoLx || x > torsoRx)
                        leftArmBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);
                }
            }
        }

        private static void BakeFrontRightArmVolumeAndOutline(
            Color32[] rightArmBuf, Vector2 shoulderWorld, Vector2 elbowWorld, Vector2 handWorld)
        {
            Vector2 upperDir = (elbowWorld - shoulderWorld).normalized;
            Vector2 upperTopNormal = new Vector2(upperDir.y, -upperDir.x);
            if (upperTopNormal.x + upperTopNormal.y < 0f) upperTopNormal = -upperTopNormal;

            Vector2 lowerDir = (handWorld - elbowWorld).normalized;
            Vector2 lowerTopNormal = new Vector2(-lowerDir.y, lowerDir.x);
            if (lowerTopNormal.y < 0f) lowerTopNormal = -lowerTopNormal;

            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    Color32 c = rightArmBuf[y * FrameSize + x];
                    if (c.a <= 10 || IsExactOutlineColor(c)) continue;

                    bool isJacketSleeve =
                        (c.r == ColJacketHi.r && c.g == ColJacketHi.g && c.b == ColJacketHi.b) ||
                        (c.r == ColJacketBase.r && c.g == ColJacketBase.g && c.b == ColJacketBase.b) ||
                        (c.r == ColJacketDark.r && c.g == ColJacketDark.g && c.b == ColJacketDark.b);
                    if (!isJacketSleeve) continue;

                    Vector2 pt = new Vector2(x + 0.5f, y + 0.5f);
                    float distUpper = Vector2.Distance(pt, Vector2.Lerp(shoulderWorld, elbowWorld, 0.5f));
                    float distLower = Vector2.Distance(pt, Vector2.Lerp(elbowWorld, handWorld, 0.45f));

                    float signedPerp = (distUpper <= distLower)
                        ? Vector2.Dot(pt - shoulderWorld, upperTopNormal)
                        : Vector2.Dot(pt - elbowWorld, lowerTopNormal);

                    if (signedPerp > 0.35f)
                        rightArmBuf[y * FrameSize + x] = ColJacketHi;
                    else if (signedPerp < -0.35f)
                        rightArmBuf[y * FrameSize + x] = ColJacketDark;
                    else
                        rightArmBuf[y * FrameSize + x] = ColJacketBase;
                }
            }

            // Unbroken 8-connected 1px #141215 separation outline around all non-outline right-arm pixels
            Color32[] copy = (Color32[])rightArmBuf.Clone();
            int[] dx8 = { -1, 1, 0, 0, -1, 1, -1, 1 };
            int[] dy8 = { 0, 0, -1, 1, -1, -1, 1, 1 };
            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;
                    for (int k = 0; k < 8; k++)
                    {
                        Color32 nc = copy[(y + dy8[k]) * FrameSize + (x + dx8[k])];
                        if (nc.a > 10 && !IsExactOutlineColor(nc))
                        {
                            rightArmBuf[y * FrameSize + x] = ColSeamOutline;
                            break;
                        }
                    }
                }
            }
        }

        private static void BlitRotatedKnifeWithEffects(
            Color32[] knifeBuf, Texture2D knifeTex, Vector2 localPivot, Vector2 worldPivot, float degCCW,
            bool addTelegraphGlint, int thrustSmearPx)
        {
            BlitRotatedPart(knifeBuf, knifeTex, localPivot, worldPivot, degCCW, PartFilter.All);

            int minBladeX = Mathf.Max(1, Mathf.RoundToInt(worldPivot.x) + 1);
            int maxBladeX = -1;
            int tipY = Mathf.RoundToInt(worldPivot.y);
            int[] colMinY = new int[FrameSize];
            int[] colMaxY = new int[FrameSize];

            for (int x = 0; x < FrameSize; x++)
            {
                colMinY[x] = FrameSize;
                colMaxY[x] = -1;
                for (int y = 0; y < FrameSize; y++)
                {
                    if (knifeBuf[y * FrameSize + x].a > 10)
                    {
                        if (y < colMinY[x]) colMinY[x] = y;
                        if (y > colMaxY[x]) colMaxY[x] = y;
                        if (x > maxBladeX)
                        {
                            maxBladeX = x;
                            tipY = y;
                        }
                    }
                }
            }

            // Repair only isolated 1px nearest-neighbor upward notches on the lower cutting edge,
            // never altering diagonal slopes or the blade tip (preserves exact 12px straight blade length & shape).
            for (int x = minBladeX + 1; x <= maxBladeX - 2; x++)
            {
                if (colMaxY[x] < 0) continue;
                int prevMinY = colMinY[x - 1];
                int nextMinY = (x + 1 < FrameSize) ? colMinY[x + 1] : FrameSize;
                if (prevMinY >= FrameSize || nextMinY >= FrameSize) continue;

                if (colMinY[x] > prevMinY && colMinY[x] > nextMinY)
                {
                    int fillY = Mathf.Max(prevMinY, nextMinY);
                    knifeBuf[fillY * FrameSize + x] = ColBladeWhite;
                    colMinY[x] = fillY;
                }
            }

            if (maxBladeX < 0) return;

            // F3 only: detached 1px thin slate-blue thrust smear (3px length, #8FA3B8 -> #566575) separated 2px ahead (+X) of blade tip
            if (thrustSmearPx > 0)
            {
                const int gapPx = 2;
                int smearY = Mathf.Clamp(tipY, 1, FrameSize - 2);
                for (int s = 0; s < thrustSmearPx; s++)
                {
                    int sx = maxBladeX + gapPx + s;
                    if (sx >= FrameSize - 1) break;
                    Color32 smearCol = (s < thrustSmearPx - 1) ? ColSmearLight : ColSmearDark;
                    knifeBuf[smearY * FrameSize + sx] = smearCol;
                }
            }
        }

        private static void BlitRightFistOverGrip(Color32[] dst, Color32[] rightArmBuf, Vector2 handWorld)
        {
            int minX = Mathf.Max(0, Mathf.FloorToInt(handWorld.x - 2f));
            int maxX = Mathf.Min(FrameSize - 1, Mathf.CeilToInt(handWorld.x + 2f));
            int minY = Mathf.Max(0, Mathf.FloorToInt(handWorld.y - 2f));
            int maxY = Mathf.Min(FrameSize - 1, Mathf.CeilToInt(handWorld.y + 2f));

            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    Color32 c = rightArmBuf[y * FrameSize + x];
                    if (c.a > 10 && !IsExactOutlineColor(c))
                        dst[y * FrameSize + x] = c;
                }
            }
        }

        private static void FillInteriorOnePixelHoles(Color32[] buf)
        {
            Color32[] copy = (Color32[])buf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;

                    int opaqueCount = 0;
                    Color32 fillCol = ColSeamOutline;
                    bool foundInterior = false;

                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nc = copy[(y + dy4[k]) * FrameSize + (x + dx4[k])];
                        if (nc.a > 10)
                        {
                            opaqueCount++;
                            if (!IsExactOutlineColor(nc) && !foundInterior)
                            {
                                fillCol = nc;
                                foundInterior = true;
                            }
                            else if (!foundInterior)
                            {
                                fillCol = nc;
                            }
                        }
                    }

                    if (opaqueCount >= 3)
                    {
                        fillCol.a = 255;
                        buf[y * FrameSize + x] = fillCol;
                    }
                }
            }
        }

        private static void RepairExposedCharacterOutline(Color32[] buf, int headStartRow)
        {
            Color32[] copy = (Color32[])buf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < FrameSize - 1; y++)
            {
                if (y >= headStartRow) continue;

                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a > 10) continue;

                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nc = copy[(y + dy4[k]) * FrameSize + (x + dx4[k])];
                        if (nc.a > 10 && !IsExactOutlineColor(nc))
                        {
                            buf[y * FrameSize + x] = ColSeamOutline;
                            break;
                        }
                    }
                }
            }
        }

        private static void AlphaComposite(Color32[] dst, Color32[] src)
        {
            for (int i = 0; i < dst.Length; i++)
            {
                if (src[i].a > 10)
                {
                    Color32 c = src[i];
                    c.a = 255;
                    dst[i] = c;
                }
            }
        }

        private static int GetMinOpaqueY(Color32[] buf)
        {
            for (int y = 0; y < FrameSize; y++)
                for (int x = 0; x < FrameSize; x++)
                    if (buf[y * FrameSize + x].a > 10)
                        return y;
            return FrameSize;
        }

        private static int GetMaxOpaqueY(Color32[] buf)
        {
            for (int y = FrameSize - 1; y >= 0; y--)
                for (int x = 0; x < FrameSize; x++)
                    if (buf[y * FrameSize + x].a > 10)
                        return y;
            return -1;
        }

        private static void ShiftBufferY(Color32[] buf, int deltaY)
        {
            if (deltaY == 0) return;
            Color32[] tmp = new Color32[buf.Length];
            for (int y = 0; y < FrameSize; y++)
            {
                int ny = y + deltaY;
                if (ny >= 0 && ny < FrameSize)
                    Array.Copy(buf, y * FrameSize, tmp, ny * FrameSize, FrameSize);
            }
            Array.Copy(tmp, buf, buf.Length);
        }

        private static bool IsExactOutlineColor(Color32 c)
        {
            return (c.r == ColOutline.r && c.g == ColOutline.g && c.b == ColOutline.b) ||
                   (c.r == ColSeamOutline.r && c.g == ColSeamOutline.g && c.b == ColSeamOutline.b);
        }

        private static Vector2 RotateVector(Vector2 v, float degCCW)
        {
            float rad = degCCW * Mathf.Deg2Rad;
            float cos = Mathf.Cos(rad);
            float sin = Mathf.Sin(rad);
            return new Vector2(v.x * cos - v.y * sin, v.x * sin + v.y * cos);
        }

        private static Vector2 TransformLocalToWorld(Vector2 localPos, Vector2 localPivot, float degCCW, Vector2 worldPivot)
        {
            return worldPivot + RotateVector(localPos - localPivot, degCCW);
        }

        private static bool GetOpaqueBounds(Texture2D tex, out int minX, out int minY, out int maxX, out int maxY)
        {
            minX = tex.width; minY = tex.height; maxX = -1; maxY = -1;
            Color32[] px = tex.GetPixels32();
            for (int y = 0; y < tex.height; y++)
                for (int x = 0; x < tex.width; x++)
                    if (px[y * tex.width + x].a > 10)
                    {
                        if (x < minX) minX = x; if (y < minY) minY = y;
                        if (x > maxX) maxX = x; if (y > maxY) maxY = y;
                    }
            return maxX >= minX && maxY >= minY;
        }

        private static Texture2D LoadPngBytes(string absPath)
        {
            byte[] bytes = File.ReadAllBytes(absPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };
            tex.LoadImage(bytes, false);
            return tex;
        }

        // =====================================================================
        // 4x Nearest-Neighbor Verification Sheet (1536x256, 1 Row x 6 Frames)
        // =====================================================================
        private static void BuildPreviewSheet(Color32[][] framePixels, AttackFramePose[] poses, string absPreviewPath)
        {
            var preview = new Texture2D(PreviewWidth, PreviewHeight, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point
            };

            Color32 bgA = new Color32(24, 28, 38, 255);
            Color32 bgB = new Color32(31, 36, 48, 255);
            Color32 cellBorder = new Color32(75, 88, 114, 255);
            Color32 groundLine = new Color32(0, 230, 180, 255);
            Color32 crownLine = new Color32(255, 105, 105, 200);
            Color32 labelCol = new Color32(255, 180, 130, 255);

            int cellW = FrameSize * PreviewScale; // 256
            int groundPy = 0;
            int crownPy = StandingCrownY * PreviewScale + (PreviewScale - 1);

            for (int y = 0; y < PreviewHeight; y++)
            {
                for (int x = 0; x < PreviewWidth; x++)
                {
                    Color32 col = (((x / 16) + (y / 16)) % 2 == 0) ? bgA : bgB;
                    if (x > 0 && x % cellW == 0) col = cellBorder;
                    if (y == groundPy || y == groundPy + 1) col = groundLine;
                    if (y == crownPy && (x / 8) % 2 == 0) col = crownLine;
                    preview.SetPixel(x, y, col);
                }
            }

            for (int f = 0; f < FrameCount; f++)
            {
                int cellLeft = f * cellW;
                DrawPixelText(preview, cellLeft + 10, PreviewHeight - 10, poses[f].Label, 2, labelCol);

                Color32[] fp = framePixels[f];
                for (int y = 0; y < FrameSize; y++)
                {
                    for (int x = 0; x < FrameSize; x++)
                    {
                        Color32 c = fp[y * FrameSize + x];
                        if (c.a <= 10) continue;
                        c.a = 255;
                        for (int sy = 0; sy < PreviewScale; sy++)
                        {
                            int py = y * PreviewScale + sy;
                            if (py <= groundPy + 1) continue; // Keep Y=0 green ground line continuous with boot soles resting flush on top
                            for (int sx = 0; sx < PreviewScale; sx++)
                                preview.SetPixel(cellLeft + x * PreviewScale + sx, py, c);
                        }
                    }
                }
            }

            preview.Apply(false);
            Directory.CreateDirectory(Path.GetDirectoryName(absPreviewPath) ?? string.Empty);
            File.WriteAllBytes(absPreviewPath, preview.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(preview);
        }

        private static void ConfigureAndSliceAttackSheet(string relPath)
        {
            var importer = AssetImporter.GetAtPath(relPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = SheetPPU;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();

            var factory = new SpriteDataProviderFactories();
            factory.Init();
            var dataProvider = factory.GetSpriteEditorDataProviderFromObject(importer);
            if (dataProvider != null)
            {
                dataProvider.InitSpriteEditorDataProvider();
                var rects = new SpriteRect[FrameCount];
                for (int i = 0; i < FrameCount; i++)
                {
                    rects[i] = new SpriteRect
                    {
                        name = $"Enemy_Knife_Attack_{i}",
                        spriteID = GUID.Generate(),
                        rect = new Rect(i * FrameSize, 0, FrameSize, FrameSize),
                        alignment = SpriteAlignment.BottomCenter,
                        pivot = new Vector2(0.5f, 0f)
                    };
                }
                dataProvider.SetSpriteRects(rects);
                dataProvider.Apply();
                importer.SaveAndReimport();
            }
        }

        private static void ConfigurePreviewImporter(string relPath)
        {
            var importer = AssetImporter.GetAtPath(relPath) as TextureImporter;
            if (importer == null) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;
            importer.SaveAndReimport();
        }

        private static void DrawPixelText(Texture2D tex, int startX, int topY, string text, int scale, Color32 col)
        {
            int cursorX = startX;
            foreach (char ch in text)
            {
                string[] glyph = GetGlyph3x5(ch);
                for (int row = 0; row < 5; row++)
                {
                    for (int colIdx = 0; colIdx < 3; colIdx++)
                    {
                        if (glyph[row][colIdx] != '1') continue;
                        for (int sy = 0; sy < scale; sy++)
                            for (int sx = 0; sx < scale; sx++)
                            {
                                int px = cursorX + colIdx * scale + sx;
                                int py = topY - row * scale - sy;
                                if (px >= 0 && px < tex.width && py >= 0 && py < tex.height)
                                    tex.SetPixel(px, py, col);
                            }
                    }
                }
                cursorX += 4 * scale;
            }
        }

        private static string[] GetGlyph3x5(char ch) => char.ToUpperInvariant(ch) switch
        {
            'F' => new[] { "111", "100", "110", "100", "100" },
            '1' => new[] { "010", "110", "010", "010", "111" },
            '2' => new[] { "111", "001", "111", "100", "111" },
            '3' => new[] { "111", "001", "111", "001", "111" },
            '4' => new[] { "101", "101", "111", "001", "001" },
            '5' => new[] { "111", "100", "111", "001", "111" },
            '6' => new[] { "111", "100", "111", "101", "111" },
            _ => new[] { "000", "000", "000", "000", "000" }
        };
    }
}
