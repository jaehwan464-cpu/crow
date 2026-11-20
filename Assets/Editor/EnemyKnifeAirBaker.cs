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
    public static class EnemyKnifeAirBaker
    {
        private const int FrameSize = 64;
        private const int FrameCount = 4;
        private const int SheetWidth = FrameSize * FrameCount; // 256
        private const float SheetPPU = 64f;

        private const int PreviewScale = 4;
        private const int PreviewWidth = SheetWidth * PreviewScale; // 1024
        private const int PreviewHeight = FrameSize * PreviewScale; // 256
        private const int StandingCrownY = 54;

        private const string PartsRelDir = "Assets/Sprites/Enemies/Knife/Parts";
        private const string JumpSheetRelPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Jump.png";
        private const string FallSheetRelPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Fall.png";
        private const string JumpPreviewRelPath = "Assets/Sprites/Enemies/Knife/preview_knife_jump_v1.png";
        private const string FallPreviewRelPath = "Assets/Sprites/Enemies/Knife/preview_knife_fall_v1.png";

        private static readonly Color32 ColOutline = new Color32(18, 16, 20, 255);        // #121014
        private static readonly Color32 ColSeamOutline = new Color32(20, 18, 21, 255);    // #141215
        private static readonly Color32 ColInnerTee = new Color32(30, 32, 38, 255);       // #1E2026
        private static readonly Color32 ColJacketDark = new Color32(51, 5, 10, 255);      // #33050A
        private static readonly Color32 ColJacketBase = new Color32(94, 15, 23, 255);     // #5E0F17
        private static readonly Color32 ColJacketHi = new Color32(133, 26, 36, 255);      // #851A24
        private static readonly Color32 ColBeltBase = new Color32(17, 19, 24, 255);       // #111318
        private static readonly Color32 ColSilverBuckle = new Color32(184, 196, 208, 255);// #B8C4D0
        private static readonly Color32 ColBladeSilver = new Color32(200, 212, 224, 255); // #C8D4E0
        private static readonly Color32 ColBladeWhite = new Color32(255, 255, 255, 255);  // #FFFFFF

        private enum PartFilter
        {
            All,
            OutlinesOnly,
            InteriorOnly
        }

        private enum TorsoYawMode
        {
            Open,
            Neutral,
            Closed
        }

        private struct AirFramePose
        {
            public string Label;
            public float PelvisX;
            public int TargetMinY;
            public int RelativeTorsoLiftY;
            public float TorsoPitchDeg;
            public TorsoYawMode YawMode;

            public float FrontThighDeg;
            public float FrontCalfDeg;

            public float BackThighDeg;
            public float BackCalfDeg;

            public float RightUpperDeg;
            public float RightLowerDeg;
            public float KnifeDeg;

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

        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(16.0f, 9.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(15.5f, 7.0f);
        private static readonly Vector2 TorsoLocalFrontShoulder = new Vector2(12.2f, 17.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderFwd = new Vector2(16.2f, 17.8f);
        private static readonly Vector2 TorsoLocalLeftShoulderMid = new Vector2(13.8f, 17.5f);
        private static readonly Vector2 TorsoLocalLeftShoulderBack = new Vector2(10.5f, 17.5f);
        private static readonly Vector2 PelvisLocalBelt = new Vector2(15.5f, 17.0f);

        private static readonly Vector2 ArmUpLocalShoulder = new Vector2(15.5f, 18.5f);
        private static readonly Vector2 ArmUpLocalElbow = new Vector2(15.5f, 12.5f);
        private static readonly Vector2 ArmLoLocalElbow = new Vector2(15.5f, 19.0f);
        private static readonly Vector2 ArmLoLocalHand = new Vector2(15.5f, 11.5f);
        private static readonly Vector2 KnifeLocalGrip = new Vector2(15.5f, 22.8f);

        private static readonly Vector2 ThighLocalHip = new Vector2(15.25f, 20.5f);
        private static readonly Vector2 ThighLocalKnee = new Vector2(15.0f, 10.5f);
        private static readonly Vector2 CalfLocalKnee = new Vector2(15.0f, 21.5f);

        [MenuItem("Tools/CROW/Bake Enemy Knife Jump & Fall (12 Aligned PNGs)")]
        public static void BakeAllFromMenu()
        {
            Debug.Log(BakeAll());
        }

        [MenuItem("Tools/CROW/Wire Enemy Knife Jump & Fall Clips & Animator")]
        public static void WireAirClipsAndAnimatorFromMenu()
        {
            Debug.Log(WireAirClipsAndAnimator());
        }

        public static string WireAirClipsAndAnimator()
        {
            const string animDir = "Assets/Animations/Enemies/Knife";
            const string jumpClipPath = animDir + "/Enemy_Knife_Jump.anim";
            const string fallClipPath = animDir + "/Enemy_Knife_Fall.anim";
            const string controllerPath = animDir + "/Enemy_Knife_Animator.controller";

            Sprite[] jumpSprites = AssetDatabase.LoadAllAssetsAtPath(JumpSheetRelPath)
                .OfType<Sprite>()
                .OrderBy(s => s.rect.x)
                .ToArray();
            Sprite[] fallSprites = AssetDatabase.LoadAllAssetsAtPath(FallSheetRelPath)
                .OfType<Sprite>()
                .OrderBy(s => s.rect.x)
                .ToArray();

            if (jumpSprites.Length < FrameCount)
                throw new InvalidOperationException($"Expected {FrameCount} sliced sprites in {JumpSheetRelPath}, found {jumpSprites.Length}.");
            if (fallSprites.Length < FrameCount)
                throw new InvalidOperationException($"Expected {FrameCount} sliced sprites in {FallSheetRelPath}, found {fallSprites.Length}.");

            AnimationClip jumpClip = CreateOrUpdateSpriteClip(jumpClipPath, "Enemy_Knife_Jump", 30f, false, new[]
            {
                (0.00f, jumpSprites[0]), // F1: Crouched Takeoff Push-off
                (0.06f, jumpSprites[1]), // F2: Rising Ascent 1
                (0.14f, jumpSprites[2]), // F3: Rising Ascent 2
                (0.24f, jumpSprites[3]), // F4: Apex Hang
                (0.38f, jumpSprites[3])
            });

            AnimationClip fallClip = CreateOrUpdateSpriteClip(fallClipPath, "Enemy_Knife_Fall", 10f, true, new[]
            {
                (0.00f, fallSprites[0]),
                (0.10f, fallSprites[1]),
                (0.20f, fallSprites[2]),
                (0.30f, fallSprites[3])
            });

            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
                throw new FileNotFoundException($"Missing AnimatorController at {controllerPath}");

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState idleState = sm.states.Select(s => s.state).FirstOrDefault(s => s.name == "Enemy_Knife_Idle");
            if (idleState == null)
                throw new InvalidOperationException("Missing Enemy_Knife_Idle state in Enemy_Knife_Animator.controller");

            void RemoveAirState(string stateName)
            {
                foreach (var tr in sm.anyStateTransitions.Where(t => t.destinationState != null && t.destinationState.name == stateName).ToArray())
                    sm.RemoveAnyStateTransition(tr);
                foreach (var child in sm.states.Where(s => s.state.name == stateName).ToArray())
                    sm.RemoveState(child.state);
            }

            RemoveAirState("Enemy_Knife_Jump");
            RemoveAirState("Enemy_Knife_Fall");

            AnimatorState jumpState = sm.AddState("Enemy_Knife_Jump", new Vector3(280f, 240f, 0f));
            jumpState.motion = jumpClip;

            AnimatorState fallState = sm.AddState("Enemy_Knife_Fall", new Vector3(280f, 320f, 0f));
            fallState.motion = fallClip;

            bool hasCancel = controller.parameters.Any(p => p.name == "CancelAttack");

            void AddAirTransitions(AnimatorState airState, int moveStateValue)
            {
                var anyTr = sm.AddAnyStateTransition(airState);
                anyTr.hasExitTime = false;
                anyTr.duration = 0f;
                anyTr.canTransitionToSelf = false;
                anyTr.AddCondition(AnimatorConditionMode.Equals, moveStateValue, "MoveState");

                var toIdle = airState.AddTransition(idleState);
                toIdle.hasExitTime = false;
                toIdle.duration = 0f;
                toIdle.AddCondition(AnimatorConditionMode.Equals, 0, "MoveState");

                if (hasCancel)
                {
                    var cancelToIdle = airState.AddTransition(idleState);
                    cancelToIdle.hasExitTime = false;
                    cancelToIdle.duration = 0f;
                    cancelToIdle.AddCondition(AnimatorConditionMode.If, 0f, "CancelAttack");
                }
            }

            AddAirTransitions(jumpState, 6);
            AddAirTransitions(fallState, 7);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            bool sceneDirty = SceneManager.GetActiveScene().isDirty;
            return $"Wired Enemy_Knife_Jump.anim (MoveState=6) + Enemy_Knife_Fall.anim (MoveState=7) into Enemy_Knife_Animator.controller | SceneDirty={sceneDirty}";
        }

        private static AnimationClip CreateOrUpdateSpriteClip(
            string clipRelPath, string clipName, float sampleRate, bool loopTime, (float time, Sprite sprite)[] keys)
        {
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipRelPath);
            bool isNew = clip == null;
            if (isNew)
                clip = new AnimationClip { name = clipName };

            clip.frameRate = sampleRate;
            var binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            var keyframes = new ObjectReferenceKeyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                keyframes[i] = new ObjectReferenceKeyframe { time = keys[i].time, value = keys[i].sprite };
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loopTime;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew)
                AssetDatabase.CreateAsset(clip, clipRelPath);
            else
                EditorUtility.SetDirty(clip);

            return clip;
        }

        public static string BakeAll()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string absPartsDir = Path.Combine(projectRoot, PartsRelDir);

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
                string jumpSummary = BakeMotionSheet(
                    projectRoot, parts, BuildJumpPoses(),
                    JumpSheetRelPath, "Enemy_Knife_Jump", JumpPreviewRelPath);

                string fallSummary = BakeMotionSheet(
                    projectRoot, parts, BuildFallPoses(),
                    FallSheetRelPath, "Enemy_Knife_Fall", FallPreviewRelPath);

                AssetDatabase.Refresh();
                ConfigureAndSliceSheet(JumpSheetRelPath, "Enemy_Knife_Jump");
                ConfigureAndSliceSheet(FallSheetRelPath, "Enemy_Knife_Fall");
                ConfigurePreviewImporter(JumpPreviewRelPath);
                ConfigurePreviewImporter(FallPreviewRelPath);
                AssetDatabase.SaveAssets();

                bool sceneDirty = SceneManager.GetActiveScene().isDirty;
                return $"{jumpSummary}\n{fallSummary}\nSceneDirty={sceneDirty}";
            }
            finally
            {
                for (int i = 0; i < parts.Length; i++)
                    if (parts[i] != null) UnityEngine.Object.DestroyImmediate(parts[i]);
            }
        }

        private static string BakeMotionSheet(
            string projectRoot, Texture2D[] parts, AirFramePose[] poses,
            string sheetRelPath, string spritePrefix, string previewRelPath)
        {
            Color32[][] framePixels = new Color32[FrameCount][];
            var metrics = new List<string>();

            for (int f = 0; f < FrameCount; f++)
            {
                framePixels[f] = RenderAirFrame(parts, poses[f]);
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

            string absSheetPath = Path.Combine(projectRoot, sheetRelPath);
            Directory.CreateDirectory(Path.GetDirectoryName(absSheetPath) ?? string.Empty);
            File.WriteAllBytes(absSheetPath, sheetTex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheetTex);

            string absPreviewPath = Path.Combine(projectRoot, previewRelPath);
            BuildPreviewSheet(framePixels, poses, absPreviewPath);

            return $"Baked {spritePrefix}.png (256x64) + {Path.GetFileName(previewRelPath)} (1024x256) | {string.Join(", ", metrics)}";
        }

        private static AirFramePose[] BuildJumpPoses()
        {
            return new[]
            {
                // F1: Crouched Launch (Back foot pushes off Y=0, front knee tucked high, lead left arm drives UP-FORWARD, knife pulled back clear of knee)
                new AirFramePose
                {
                    Label = "F1",
                    PelvisX = 29.0f,
                    TargetMinY = 0,
                    RelativeTorsoLiftY = 21,
                    TorsoPitchDeg = 14f,
                    YawMode = TorsoYawMode.Open,
                    FrontThighDeg = 68f,
                    FrontCalfDeg = -44f,
                    BackThighDeg = -34f,
                    BackCalfDeg = -28f,
                    RightUpperDeg = -32f,
                    RightLowerDeg = 28f,
                    KnifeDeg = 46f,
                    LeftUpperDeg = 62f,
                    LeftLowerDeg = 132f
                },
                // F2: Rising Ascent 1 (Airborne Y=4, high tucked lead knee, left arm reaching upward, right arm & knife poised cleanly behind knee)
                new AirFramePose
                {
                    Label = "F2",
                    PelvisX = 29.0f,
                    TargetMinY = 4,
                    RelativeTorsoLiftY = 22,
                    TorsoPitchDeg = 11f,
                    YawMode = TorsoYawMode.Open,
                    FrontThighDeg = 76f,
                    FrontCalfDeg = -46f,
                    BackThighDeg = -20f,
                    BackCalfDeg = -42f,
                    RightUpperDeg = -28f,
                    RightLowerDeg = 36f,
                    KnifeDeg = 52f,
                    LeftUpperDeg = 72f,
                    LeftLowerDeg = 142f
                },
                // F3: Rising Ascent 2 (Airborne Y=7, full upward tuck, back leg trailing behind, front knee still tucked high)
                new AirFramePose
                {
                    Label = "F3",
                    PelvisX = 29.0f,
                    TargetMinY = 7,
                    RelativeTorsoLiftY = 22,
                    TorsoPitchDeg = 9f,
                    YawMode = TorsoYawMode.Open,
                    FrontThighDeg = 72f,
                    FrontCalfDeg = -40f,
                    BackThighDeg = -24f,
                    BackCalfDeg = -52f,
                    RightUpperDeg = -24f,
                    RightLowerDeg = 42f,
                    KnifeDeg = 56f,
                    LeftUpperDeg = 46f,
                    LeftLowerDeg = 114f
                },
                // F4: Apex Hang (Airborne Y=6, knees opening slightly toward descent, non-knife arm settles into front guard)
                new AirFramePose
                {
                    Label = "F4",
                    PelvisX = 29.0f,
                    TargetMinY = 6,
                    RelativeTorsoLiftY = 22,
                    TorsoPitchDeg = 9f,
                    YawMode = TorsoYawMode.Open,
                    FrontThighDeg = 56f,
                    FrontCalfDeg = -28f,
                    BackThighDeg = -22f,
                    BackCalfDeg = -44f,
                    RightUpperDeg = -18f,
                    RightLowerDeg = 58f,
                    KnifeDeg = 66f,
                    LeftUpperDeg = 36f,
                    LeftLowerDeg = 102f
                }
            };
        }

        private static AirFramePose[] BuildFallPoses()
        {
            return new[]
            {
                // F1: Bracing Descent 1 (Airborne Y=4, back leg extended down-back, front knee tucked forward-down, non-knife arm held in front guard)
                new AirFramePose
                {
                    Label = "F1",
                    PelvisX = 29.0f,
                    TargetMinY = 4,
                    RelativeTorsoLiftY = 22,
                    TorsoPitchDeg = 11f,
                    YawMode = TorsoYawMode.Closed,
                    FrontThighDeg = 44f,
                    FrontCalfDeg = -24f,
                    BackThighDeg = -18f,
                    BackCalfDeg = -32f,
                    RightUpperDeg = 14f,
                    RightLowerDeg = 76f,
                    KnifeDeg = 78f,
                    LeftUpperDeg = 32f,
                    LeftLowerDeg = 98f
                },
                // F2: Bracing Descent 2 (Airborne Y=3, subtle descent compression & natural front-guard balance)
                new AirFramePose
                {
                    Label = "F2",
                    PelvisX = 29.0f,
                    TargetMinY = 3,
                    RelativeTorsoLiftY = 21,
                    TorsoPitchDeg = 12f,
                    YawMode = TorsoYawMode.Closed,
                    FrontThighDeg = 48f,
                    FrontCalfDeg = -28f,
                    BackThighDeg = -21f,
                    BackCalfDeg = -36f,
                    RightUpperDeg = 16f,
                    RightLowerDeg = 80f,
                    KnifeDeg = 80f,
                    LeftUpperDeg = 36f,
                    LeftLowerDeg = 104f
                },
                // F3: Bracing Descent 3 (Airborne Y=3, mid-fall hold)
                new AirFramePose
                {
                    Label = "F3",
                    PelvisX = 29.0f,
                    TargetMinY = 3,
                    RelativeTorsoLiftY = 21,
                    TorsoPitchDeg = 12f,
                    YawMode = TorsoYawMode.Closed,
                    FrontThighDeg = 46f,
                    FrontCalfDeg = -26f,
                    BackThighDeg = -20f,
                    BackCalfDeg = -34f,
                    RightUpperDeg = 15f,
                    RightLowerDeg = 78f,
                    KnifeDeg = 79f,
                    LeftUpperDeg = 34f,
                    LeftLowerDeg = 100f
                },
                // F4: Bracing Descent 4 (Airborne Y=4, smooth loop bridge back to F1)
                new AirFramePose
                {
                    Label = "F4",
                    PelvisX = 29.0f,
                    TargetMinY = 4,
                    RelativeTorsoLiftY = 22,
                    TorsoPitchDeg = 11f,
                    YawMode = TorsoYawMode.Closed,
                    FrontThighDeg = 42f,
                    FrontCalfDeg = -22f,
                    BackThighDeg = -17f,
                    BackCalfDeg = -30f,
                    RightUpperDeg = 13f,
                    RightLowerDeg = 74f,
                    KnifeDeg = 76f,
                    LeftUpperDeg = 30f,
                    LeftLowerDeg = 94f
                }
            };
        }

        private static Color32[] RenderAirFrame(Texture2D[] parts, AirFramePose pose)
        {
            float pelvisCenterX = pose.PelvisX;
            const int padBase = 8; // Render high enough to avoid bottom clipping before TargetMinY shift
            int beltY = pose.RelativeTorsoLiftY + padBase;
            int hemY = beltY + 1;
            float torsoCCWDeg = -pose.TorsoPitchDeg;

            Vector2 waistWorld = new Vector2(pelvisCenterX, hemY);
            Vector2 frontShoulderWorld = TransformLocalToWorld(TorsoLocalFrontShoulder, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            Vector2 leftShoulderLocal = pose.LeftUpperDeg >= 15f
                ? TorsoLocalLeftShoulderFwd
                : (pose.LeftUpperDeg <= -40f ? TorsoLocalLeftShoulderBack : TorsoLocalLeftShoulderMid);
            Vector2 backShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);

            // 1) Render Front Leg (09/10 light tone) & Back Leg (11/12 dark tone) attached directly at hip
            Vector2 frontHipWorld = new Vector2(pelvisCenterX + 1.0f, beltY - 0.5f);
            Vector2 backHipWorld = new Vector2(pelvisCenterX - 1.0f, beltY - 0.5f);

            Color32[] frontLegBuf = RenderTwoSegmentLimb(
                parts[8], ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg,
                parts[9], CalfLocalKnee, pose.FrontCalfDeg, frontHipWorld);
            Color32[] backLegBuf = RenderTwoSegmentLimb(
                parts[10], ThighLocalHip, ThighLocalKnee, pose.BackThighDeg,
                parts[11], CalfLocalKnee, pose.BackCalfDeg, backHipWorld);

            // 2) Render Torso (02_Torso) with Pitch + Yaw clothing baking
            Color32[] torsoBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(torsoBuf, parts[1], TorsoLocalWaist, waistWorld, torsoCCWDeg, PartFilter.All);
            BakeTorsoDetails(torsoBuf, pose, hemY, out int collarBaseLx, out int bodyTopY);

            // 3) Render Pelvis (03_Pelvis) & front-center 2px silver belt buckle (#B8C4D0)
            Color32[] pelvisBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedPart(pelvisBuf, parts[2], PelvisLocalBelt, new Vector2(pelvisCenterX, beltY), 0f, PartFilter.All);
            BakePelvisBeltAndFrontBuckle(pelvisBuf, beltY, torsoBuf, hemY);

            // 4) Unrotated 0-deg Head (01_Head) tucked 1px overlapping right in front of tilted stand-up collar
            Color32[] headBuf = new Color32[FrameSize * FrameSize];
            GetOpaqueBounds(parts[0], out _, out int headMinY, out _, out _);
            int headTargetCenterX = collarBaseLx + 5;
            int headOx = Mathf.RoundToInt(headTargetCenterX - HeadLocalBottomCenter.x);
            int headOy = bodyTopY - headMinY;
            StampUnrotatedPartExact(headBuf, parts[0], headOx, headOy);

            // 5) Left Arm (06/07 Back) & Right Arm (04/05 Front with unbroken 1px separation outline)
            Color32[] leftArmBuf = RenderTwoSegmentLimb(
                parts[5], ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftUpperDeg,
                parts[6], ArmLoLocalElbow, pose.LeftLowerDeg, backShoulderWorld);
            FillInteriorOnePixelHoles(leftArmBuf);
            if (pose.LeftUpperDeg <= -70f)
                FillBackArmElbowSeam(leftArmBuf, backShoulderWorld, pose.LeftUpperDeg);
            RepairExposedCharacterOutline(leftArmBuf, headStartRow: FrameSize);

            if (pose.LeftUpperDeg > -40f && pose.LeftUpperDeg < 15f)
                TrimLeftArmOutsideTorso(leftArmBuf, torsoBuf);

            Vector2 rightElbowWorld = frontShoulderWorld + RotateVector(ArmUpLocalElbow - ArmUpLocalShoulder, pose.RightUpperDeg);
            Vector2 rightHandWorld = rightElbowWorld + RotateVector(ArmLoLocalHand - ArmLoLocalElbow, pose.RightLowerDeg);

            Color32[] rightArmBuf = RenderTwoSegmentLimb(
                parts[3], ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightUpperDeg,
                parts[4], ArmLoLocalElbow, pose.RightLowerDeg, frontShoulderWorld);
            FillInteriorOnePixelHoles(rightArmBuf);
            BakeFrontRightArmVolumeAndOutline(rightArmBuf, frontShoulderWorld, rightElbowWorld, rightHandWorld);

            // 6) Straight 12px Knife (08_Knife)
            Color32[] knifeBuf = new Color32[FrameSize * FrameSize];
            BlitRotatedKnifeCrisp(knifeBuf, parts[7], KnifeLocalGrip, rightHandWorld, pose.KnifeDeg);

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

            // 8) Align whole frame vertically so lowest opaque pixel lands cleanly at pose.TargetMinY
            if (pose.TargetMinY == 0)
                FlattenFinalFrameBootSoles(finalFrame);

            int finalMinY = GetMinOpaqueY(finalFrame);
            if (finalMinY < FrameSize && finalMinY != pose.TargetMinY)
                ShiftBufferY(finalFrame, pose.TargetMinY - finalMinY);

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

        private static void BakeTorsoDetails(
            Color32[] torsoBuf, AirFramePose pose, int hemY, out int collarBaseLx, out int bodyTopY)
        {
            FillInteriorOnePixelHoles(torsoBuf);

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

            for (int y = hemY + 1; y < bodyTopY; y++)
            {
                if (leftX[y] >= FrameSize || leftX[y - 1] >= FrameSize || leftX[y + 1] >= FrameSize) continue;
                if (leftX[y] < leftX[y - 1] && leftX[y] < leftX[y + 1]) leftX[y] = leftX[y - 1];
                if (leftX[y] > leftX[y - 1] && leftX[y] > leftX[y + 1]) leftX[y] = leftX[y - 1];
                if (rightX[y] > rightX[y - 1] && rightX[y] > rightX[y + 1]) rightX[y] = rightX[y - 1];
                if (rightX[y] < rightX[y - 1] && rightX[y] < rightX[y + 1]) rightX[y] = rightX[y - 1];
            }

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
                    case TorsoYawMode.Open:
                    {
                        int lapelBaseX = rx - 1;
                        int lapelHiX = rx - 2;
                        int teeW = (dy >= 4 && dy <= 11) ? 2 : 1;
                        int teeLeft = Mathf.Max(lx + 3, lapelHiX - teeW);
                        int seamX = teeLeft - 1;

                        for (int x = lx + 1; x < rx; x++)
                        {
                            Color32 c;
                            if (x == lapelBaseX)
                                c = ColJacketBase;
                            else if (x == lapelHiX)
                                c = dy >= 2 ? ColJacketHi : ColJacketBase;
                            else if (x >= teeLeft)
                                c = ColInnerTee;
                            else if (x == seamX)
                                c = ColSeamOutline;
                            else if (dy >= 7 && x >= lx + 2)
                                c = ColJacketHi;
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
                dst[beltY * FrameSize + x] = (x == buckleX1 || x == buckleX2) ? ColSilverBuckle : ColBeltBase;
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
                    if (torsoRx < torsoLx || x < torsoLx || x > torsoRx)
                        leftArmBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);
            }
        }

        private static void FillBackArmElbowSeam(Color32[] leftArmBuf, Vector2 shoulderWorld, float upperDeg)
        {
            Vector2 elbowWorld = shoulderWorld + RotateVector(ArmUpLocalElbow - ArmUpLocalShoulder, upperDeg);
            int ex = Mathf.RoundToInt(elbowWorld.x);
            int ey = Mathf.RoundToInt(elbowWorld.y);
            for (int y = Mathf.Max(1, ey - 1); y <= Mathf.Min(FrameSize - 2, ey + 1); y++)
            {
                for (int x = Mathf.Max(1, ex - 1); x <= Mathf.Min(FrameSize - 2, ex + 1); x++)
                {
                    Color32 c = leftArmBuf[y * FrameSize + x];
                    if (c.a <= 10 || IsExactOutlineColor(c))
                        leftArmBuf[y * FrameSize + x] = (y >= ey) ? ColJacketBase : ColJacketDark;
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

        private static void BlitRotatedKnifeCrisp(
            Color32[] knifeBuf, Texture2D knifeTex, Vector2 localPivot, Vector2 worldPivot, float degCCW)
        {
            BlitRotatedPart(knifeBuf, knifeTex, localPivot, worldPivot, degCCW, PartFilter.All);

            Color32[] copy = (Color32[])knifeBuf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };
            for (int y = 1; y < FrameSize - 1; y++)
            {
                for (int x = 1; x < FrameSize - 1; x++)
                {
                    if (copy[y * FrameSize + x].a <= 10) continue;
                    int cardNeighbors = 0;
                    for (int k = 0; k < 4; k++)
                        if (copy[(y + dy4[k]) * FrameSize + (x + dx4[k])].a > 10)
                            cardNeighbors++;
                    if (cardNeighbors == 0)
                        knifeBuf[y * FrameSize + x] = new Color32(0, 0, 0, 0);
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
                    Color32 fillCol = ColOutline;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nc = copy[(y + dy4[k]) * FrameSize + (x + dx4[k])];
                        if (nc.a > 10)
                        {
                            opaqueCount++;
                            if (!IsExactOutlineColor(nc) || fillCol.a == 0)
                                fillCol = nc;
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

        private static void FlattenFinalFrameBootSoles(Color32[] frameBuf)
        {
            int minY = GetMinOpaqueY(frameBuf);
            if (minY >= FrameSize - 2) return;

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

        private static void BuildPreviewSheet(Color32[][] framePixels, AirFramePose[] poses, string absPreviewPath)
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
                            if (py <= groundPy + 1) continue;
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

        private static void ConfigureAndSliceSheet(string relPath, string spritePrefix)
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
                        name = $"{spritePrefix}_{i}",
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
            _ => new[] { "000", "000", "000", "000", "000" }
        };
    }
}
