using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crow.Editor
{
    /// <summary>
    /// Procedural 6-frame death spritesheet baker for Enemy_Knife.
    /// Reads exclusively from the 12 isolated vertical part PNGs in Assets/Sprites/Enemies/Knife/Parts/,
    /// rotates limbs around physical joint pivots, renders the 384x64 spritesheet + 1536x256 4x preview,
    /// and guarantees Y=0 bottom alignment across all frames without modifying scene/prefab/game code.
    /// </summary>
    public static class EnemyKnifeDeathBaker
    {
        private const string PartsDir = "Assets/Sprites/Enemies/Knife/Parts";
        private const string OutputSheetPath = "Assets/Sprites/Enemies/Knife/Sheets/Enemy_Knife_Death.png";
        private const string OutputPreviewPath = "Assets/Sprites/Enemies/Knife/preview_knife_death_v3.png";
        private const string DeathClipPath = "Assets/Animations/Enemies/Knife/Enemy_Knife_Death.anim";
        private const string KnifeControllerPath = "Assets/Animations/Enemies/Knife/Enemy_Knife_Animator.controller";

        private const int FrameWidth = 64;
        private const int FrameHeight = 64;
        private const int FrameCount = 6;
        private const int PreviewScale = 4;

        // Verified vertical local joint pivots inside 32x32 part sprites (Unity Y-up pixel space).
        private static readonly Vector2 HeadLocalBottomCenter = new Vector2(16.0f, 9.0f);
        private static readonly Vector2 TorsoLocalWaist = new Vector2(15.5f, 7.0f);
        private static readonly Vector2 TorsoLocalNeck = new Vector2(15.5f, 18.0f);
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

        // Enemy_Knife locked palette (#141215 outlines, crimson jacket, charcoal tee, steel blade, crimson sparks).
        private static readonly Color32 ColOutline = new Color32(0x14, 0x12, 0x15, 0xFF);
        private static readonly Color32 ColSkin = new Color32(0xD9, 0xA0, 0x77, 0xFF);
        private static readonly Color32 ColSkinShadow = new Color32(0x96, 0x68, 0x50, 0xFF);
        private static readonly Color32 ColInnerTee = new Color32(0x1E, 0x20, 0x26, 0xFF);
        private static readonly Color32 ColJacketHi = new Color32(0x85, 0x1A, 0x24, 0xFF);
        private static readonly Color32 ColJacketBase = new Color32(0x5E, 0x0F, 0x17, 0xFF);
        private static readonly Color32 ColJacketDark = new Color32(0x33, 0x05, 0x0A, 0xFF);
        private static readonly Color32 ColSeamOutline = new Color32(0x14, 0x12, 0x15, 0xFF);
        private static readonly Color32 ColBeltBase = new Color32(0x11, 0x13, 0x18, 0xFF);
        private static readonly Color32 ColSilverBuckle = new Color32(0xB8, 0xC4, 0xD0, 0xFF);

        private enum TorsoYawMode
        {
            Open,
            Neutral
        }

        private static readonly Color32 ColSparkRed = new Color32(0xA3, 0x16, 0x21, 0xFF);

        private enum ShoulderMode
        {
            Back,
            Mid,
            Fwd
        }

        private enum PartFilter
        {
            None,
            StripBlackOutline
        }

        private struct DeathPose
        {
            public string Label;
            public float PelvisX;
            public float PelvisY;
            public float TorsoDeg;     // Backward lean is negative (e.g. -14, -78, -88)
            public float HeadDeg;      // 0 for F1~F2, tilted back negative for F3~F6
            public Vector2 HeadNudge;  // Fine adjustment in F1~F2
            public float HeadLift;     // Extra offset along rotated torso axis when tilted back

            public float FrontThighDeg;
            public float FrontCalfDeg;
            public float BackThighDeg;
            public float BackCalfDeg;

            public float RightArmUpDeg;
            public float RightArmLoDeg;
            public ShoulderMode RightShoulderMode;

            public float LeftArmUpDeg;
            public float LeftArmLoDeg;
            public ShoulderMode LeftShoulderMode;
            public Vector2 LeftShoulderOffset;
            public bool HideLeftArm;

            public float KnifeDeg;
            public bool KnifeDetached;
            public Vector2 KnifeWorldPos;
            public bool EnsureKnifeOutline;

            public bool HasHitSparks;
            public TorsoYawMode YawMode;
        }

        [MenuItem("Crow/Sprites/Bake Enemy Knife Death Sheet")]
        public static void Bake()
        {
            Dictionary<string, Texture2D> parts = LoadParts();
            DeathPose[] poses = BuildDeathPoses();

            Texture2D sheet = new Texture2D(FrameWidth * FrameCount, FrameHeight, TextureFormat.RGBA32, false);
            sheet.filterMode = FilterMode.Point;
            Color32[] sheetPixels = new Color32[sheet.width * sheet.height];
            ClearBuffer(sheetPixels, new Color32(0, 0, 0, 0));

            List<string> frameLogs = new List<string>();
            for (int i = 0; i < poses.Length; i++)
            {
                Color32[] framePixels = RenderDeathFrame(parts, poses[i], out string metrics);
                BlitFrameToSheet(framePixels, sheetPixels, i * FrameWidth, sheet.width);
                frameLogs.Add($"F{i + 1}({poses[i].Label}): {metrics}");
            }

            sheet.SetPixels32(sheetPixels);
            sheet.Apply(false, false);

            EnsureDirectoryExists(OutputSheetPath);
            File.WriteAllBytes(ToAbsolutePath(OutputSheetPath), sheet.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(sheet);

            AssetDatabase.ImportAsset(OutputSheetPath, ImportAssetOptions.ForceUpdate);
            ConfigureAndSliceDeathSheet(OutputSheetPath);

            BuildPreviewSheet(sheetPixels);
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[EnemyKnifeDeathBaker] Baked 6-frame death sheet -> {OutputSheetPath} & preview -> {OutputPreviewPath}\n" +
                      string.Join("\n", frameLogs));
        }

        [MenuItem("Crow/Sprites/Wire Enemy Knife Death Clip & Animator")]
        public static void WireDeathClipAndAnimator()
        {
            Sprite[] deathSprites = AssetDatabase.LoadAllAssetsAtPath(OutputSheetPath)
                .OfType<Sprite>()
                .OrderBy(s => s.rect.x)
                .ToArray();

            if (deathSprites.Length < FrameCount)
            {
                throw new InvalidOperationException($"Expected {FrameCount} sliced sprites in {OutputSheetPath}, found {deathSprites.Length}.");
            }

            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(DeathClipPath);
            if (clip == null)
            {
                clip = new AnimationClip { frameRate = 12f };
                AssetDatabase.CreateAsset(clip, DeathClipPath);
            }
            else
            {
                clip.frameRate = 12f;
            }

            // 6 frames at 12 FPS (0.00s..0.4167s), non-looping so F6 holds lying dead on floor.
            ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                keys[i] = new ObjectReferenceKeyframe
                {
                    time = i / 12f,
                    value = deathSprites[i]
                };
            }

            EditorCurveBinding binding = new EditorCurveBinding
            {
                type = typeof(SpriteRenderer),
                path = "",
                propertyName = "m_Sprite"
            };
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keys);

            SerializedObject clipSo = new SerializedObject(clip);
            SerializedProperty settings = clipSo.FindProperty("m_AnimationClipSettings");
            if (settings != null)
            {
                SerializedProperty loopProp = settings.FindPropertyRelative("m_LoopTime");
                if (loopProp != null) loopProp.boolValue = false;
                clipSo.ApplyModifiedPropertiesWithoutUndo();
            }
            EditorUtility.SetDirty(clip);

            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(KnifeControllerPath);
            if (controller == null)
            {
                throw new FileNotFoundException($"Missing Enemy_Knife AnimatorController at {KnifeControllerPath}");
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            AnimatorState deathState = null;
            AnimatorState idleState = null;

            foreach (ChildAnimatorState child in sm.states)
            {
                if (child.state.name == "Enemy_Knife_Death") deathState = child.state;
                else if (child.state.name == "Enemy_Knife_Idle") idleState = child.state;
            }

            if (deathState == null)
            {
                deathState = sm.AddState("Enemy_Knife_Death");
            }
            deathState.motion = clip;
            deathState.writeDefaultValues = true;

            // Remove existing AnyState -> Death duplicates and ensure clean immediate transition on MoveState == 8.
            for (int i = sm.anyStateTransitions.Length - 1; i >= 0; i--)
            {
                AnimatorStateTransition existing = sm.anyStateTransitions[i];
                if (existing.destinationState == deathState)
                {
                    sm.RemoveAnyStateTransition(existing);
                }
            }

            AnimatorStateTransition anyToDeath = sm.AddAnyStateTransition(deathState);
            anyToDeath.hasExitTime = false;
            anyToDeath.duration = 0f;
            anyToDeath.canTransitionToSelf = false;
            anyToDeath.AddCondition(AnimatorConditionMode.Equals, 8f, "MoveState");

            // Ensure clean exit back to Idle if enemy respawns/resets (MoveState != 8).
            if (idleState != null)
            {
                for (int i = deathState.transitions.Length - 1; i >= 0; i--)
                {
                    deathState.RemoveTransition(deathState.transitions[i]);
                }

                AnimatorStateTransition deathToIdle = deathState.AddTransition(idleState);
                deathToIdle.hasExitTime = false;
                deathToIdle.duration = 0f;
                deathToIdle.AddCondition(AnimatorConditionMode.NotEqual, 8f, "MoveState");
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[EnemyKnifeDeathBaker] Wired {DeathClipPath} ({deathSprites.Length} frames @ 12fps, Loop=false) -> {KnifeControllerPath} (AnyState MoveState==8 -> Enemy_Knife_Death).");
        }

        private static DeathPose[] BuildDeathPoses()
        {
            return new[]
            {
                // F1: Hit Impact (Pelvis X=23, Y=21, Torso -12, Head 0 shifted back 1px, RightArm -18/+42/Knife+68, LeftArm -52/+20, 2 hit sparks)
                new DeathPose
                {
                    Label = "HitImpact",
                    PelvisX = 23f,
                    PelvisY = 21f,
                    TorsoDeg = -12f,
                    HeadDeg = 0f,
                    HeadNudge = new Vector2(-1.0f, 0.0f),
                    HeadLift = 0f,
                    FrontThighDeg = 26f,
                    FrontCalfDeg = 6f,
                    BackThighDeg = -28f,
                    BackCalfDeg = -28f,
                    RightArmUpDeg = -18f,
                    RightArmLoDeg = 42f,
                    RightShoulderMode = ShoulderMode.Mid,
                    LeftArmUpDeg = -52f,
                    LeftArmLoDeg = 20f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = false,
                    KnifeDeg = 68f,
                    KnifeDetached = false,
                    HasHitSparks = true,
                    YawMode = TorsoYawMode.Open
                },
                // F2: Knee Buckle Forward (Pelvis X=22, Y=15, Front +48/-45, Back +25/-55, Torso -16, Head 0, Right +12/+35/Knife+68, Left -36/+10)
                new DeathPose
                {
                    Label = "KneeBuckle",
                    PelvisX = 22f,
                    PelvisY = 15f,
                    TorsoDeg = -16f,
                    HeadDeg = 0f,
                    HeadNudge = new Vector2(-0.5f, 0.0f),
                    HeadLift = 0f,
                    FrontThighDeg = 48f,
                    FrontCalfDeg = -45f,
                    BackThighDeg = 25f,
                    BackCalfDeg = -55f,
                    RightArmUpDeg = 12f,
                    RightArmLoDeg = 35f,
                    RightShoulderMode = ShoulderMode.Mid,
                    LeftArmUpDeg = -36f,
                    LeftArmLoDeg = 10f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = false,
                    KnifeDeg = 68f,
                    KnifeDetached = false,
                    EnsureKnifeOutline = false,
                    HasHitSparks = false,
                    YawMode = TorsoYawMode.Neutral
                },
                // F3: Backward Collapse — Attack-style Neutral torso (-46 deg), Head -26, Right +32/+75, Left -55/-15 (tape preserved), Knife detached at 35,5 (+115)
                new DeathPose
                {
                    Label = "Collapse",
                    PelvisX = 19f,
                    PelvisY = 8f,
                    TorsoDeg = -46f,
                    HeadDeg = -26f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.0f,
                    FrontThighDeg = 72f,
                    FrontCalfDeg = -75f,
                    BackThighDeg = 55f,
                    BackCalfDeg = -80f,
                    RightArmUpDeg = 32f,
                    RightArmLoDeg = 75f,
                    RightShoulderMode = ShoulderMode.Mid,
                    LeftArmUpDeg = -55f,
                    LeftArmLoDeg = -15f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = false,
                    KnifeDeg = 115f,
                    KnifeDetached = true,
                    KnifeWorldPos = new Vector2(35f, 5f),
                    EnsureKnifeOutline = false,
                    HasHitSparks = false,
                    YawMode = TorsoYawMode.Neutral
                },
                // F4: Ground Slam — Attack-style Neutral torso (-74), Head (-52). Back leg rests on floor (+85/+90), Front knee rebounds up (+132, calf +18).
                new DeathPose
                {
                    Label = "GroundSlam",
                    PelvisX = 17f,
                    PelvisY = 4f,
                    TorsoDeg = -74f,
                    HeadDeg = -52f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.2f,
                    FrontThighDeg = 132f,
                    FrontCalfDeg = 18f,
                    BackThighDeg = 85f,
                    BackCalfDeg = 90f,
                    RightArmUpDeg = 68f,
                    RightArmLoDeg = 62f,
                    RightShoulderMode = ShoulderMode.Fwd,
                    LeftArmUpDeg = -118f,
                    LeftArmLoDeg = -105f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = false,
                    KnifeDeg = 98f,
                    KnifeDetached = true,
                    KnifeWorldPos = new Vector2(39f, 1f),
                    EnsureKnifeOutline = true,
                    HasHitSparks = false,
                    YawMode = TorsoYawMode.Neutral
                },
                // F5: Settle — Attack-style Neutral torso (-88), Head (-76). Legs flat on Y=0, front arm straight along ribs toward pelvis, back arm hidden cleanly.
                new DeathPose
                {
                    Label = "Settle",
                    PelvisX = 16f,
                    PelvisY = 3f,
                    TorsoDeg = -88f,
                    HeadDeg = -76f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.4f,
                    FrontThighDeg = 81f,
                    FrontCalfDeg = 91f,
                    BackThighDeg = 83f,
                    BackCalfDeg = 91f,
                    RightArmUpDeg = 84f,
                    RightArmLoDeg = 78f,
                    RightShoulderMode = ShoulderMode.Fwd,
                    LeftArmUpDeg = -155f,
                    LeftArmLoDeg = -155f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = true,
                    KnifeDeg = 98f,
                    KnifeDetached = true,
                    KnifeWorldPos = new Vector2(39f, 1f),
                    EnsureKnifeOutline = true,
                    HasHitSparks = false,
                    YawMode = TorsoYawMode.Neutral
                },
                // F6: Dead Hold — Attack-style Neutral torso (-90 horizontal), Head (-78). Legs flat on Y=0, subtle boot splay, right arm resting along pelvis.
                new DeathPose
                {
                    Label = "DeadHold",
                    PelvisX = 16f,
                    PelvisY = 3f,
                    TorsoDeg = -90f,
                    HeadDeg = -78f,
                    HeadNudge = Vector2.zero,
                    HeadLift = -1.5f,
                    FrontThighDeg = 82f,
                    FrontCalfDeg = 91f,
                    BackThighDeg = 84f,
                    BackCalfDeg = 93f,
                    RightArmUpDeg = 86f,
                    RightArmLoDeg = 80f,
                    RightShoulderMode = ShoulderMode.Fwd,
                    LeftArmUpDeg = -155f,
                    LeftArmLoDeg = -155f,
                    LeftShoulderMode = ShoulderMode.Back,
                    HideLeftArm = true,
                    KnifeDeg = 98f,
                    KnifeDetached = true,
                    KnifeWorldPos = new Vector2(39f, 1f),
                    EnsureKnifeOutline = true,
                    HasHitSparks = false,
                    YawMode = TorsoYawMode.Neutral
                }
            };
        }

        private static Color32[] RenderDeathFrame(Dictionary<string, Texture2D> parts, DeathPose pose, out string metrics)
        {
            // Render inside a padded scratch canvas (96x96) so backward supine poses (X < 0, Y < 0 before grounding) never clip during assembly.
            const int PadW = 96;
            const int PadH = 96;
            const int PadOffsetX = 20;
            const int PadOffsetY = 20;

            Color32[] charBuf = new Color32[PadW * PadH];
            Color32[] knifeBuf = new Color32[PadW * PadH];
            Color32[] sparkBuf = new Color32[PadW * PadH];

            Vector2 pelvisWorld = new Vector2(pose.PelvisX + PadOffsetX, pose.PelvisY + PadOffsetY);
            float torsoCCWDeg = -pose.TorsoDeg; // Upward local +Y part: negative lean -> positive CCW rotation toward -X (backward).

            Vector2 waistWorld = pelvisWorld + new Vector2(0f, -1.0f);
            Vector2 rightShoulderLocal = SelectShoulderLocal(pose.RightShoulderMode);
            Vector2 leftShoulderLocal = SelectShoulderLocal(pose.LeftShoulderMode);

            Vector2 rightShoulderWorld = TransformLocalToWorld(rightShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld);
            Vector2 leftShoulderWorld = TransformLocalToWorld(leftShoulderLocal, TorsoLocalWaist, torsoCCWDeg, waistWorld) + pose.LeftShoulderOffset;

            // Back legs & Back arm (left arm rendered into dedicated layer first so wrist tape + fist outline stay crisp).
            Vector2 backHipWorld = pelvisWorld + new Vector2(-1.2f, -1.2f);
            Vector2 backKneeWorld = ComputeJointChild(backHipWorld, ThighLocalHip, ThighLocalKnee, pose.BackThighDeg);
            BlitRotatedPart(parts["11_Leg_Back_Thigh"], charBuf, PadW, PadH, ThighLocalHip, backHipWorld, pose.BackThighDeg);
            BlitRotatedPart(parts["12_Leg_Back_Calf"], charBuf, PadW, PadH, CalfLocalKnee, backKneeWorld, pose.BackCalfDeg);

            if (!pose.HideLeftArm)
            {
                Vector2 leftElbowWorld = ComputeJointChild(leftShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.LeftArmUpDeg);
                Color32[] leftArmLayer = new Color32[PadW * PadH];
                BlitRotatedPart(parts["06_Arm_L_Upper"], leftArmLayer, PadW, PadH, ArmUpLocalShoulder, leftShoulderWorld, pose.LeftArmUpDeg);
                BlitRotatedPart(parts["07_Arm_L_Lower"], leftArmLayer, PadW, PadH, ArmLoLocalElbow, leftElbowWorld, pose.LeftArmLoDeg);
                FillInteriorOnePixelHoles(leftArmLayer, PadW, PadH);
                ExpandOutlineAroundColors(leftArmLayer, PadW, PadH, expandSkin: true, expandTape: true, expandAll: false);
                AlphaComposite(leftArmLayer, charBuf);
            }

            // Upright Attack-style torso & pelvis built first (matching Enemy_Knife_Attack.png F1 Open & F5/F6 Neutral),
            // then rotated as unified blocks so crimson lapel, charcoal tee, stand-up collar, and silver buckle stay crisp at any angle.
            bool isSupine = pose.TorsoDeg <= -84f;
            Texture2D attackTorsoTex = BuildAttackStyleTorsoTexture(parts["02_Torso"], pose.YawMode, isSupine);
            Texture2D attackPelvisTex = BuildAttackStylePelvisTexture(parts["03_Pelvis"], attackTorsoTex);

            // Pelvis (rotated ~half of torso lean so hip belt transitions naturally).
            float pelvisCCWDeg = torsoCCWDeg * 0.65f;
            BlitRotatedPart(attackPelvisTex, charBuf, PadW, PadH, PelvisLocalBelt, pelvisWorld, pelvisCCWDeg);

            // Front leg (right leg).
            Vector2 frontHipWorld = pelvisWorld + new Vector2(1.0f, -1.0f);
            Vector2 frontKneeWorld = ComputeJointChild(frontHipWorld, ThighLocalHip, ThighLocalKnee, pose.FrontThighDeg);
            BlitRotatedPart(parts["09_Leg_Front_Thigh"], charBuf, PadW, PadH, ThighLocalHip, frontHipWorld, pose.FrontThighDeg);
            BlitRotatedPart(parts["10_Leg_Front_Calf"], charBuf, PadW, PadH, CalfLocalKnee, frontKneeWorld, pose.FrontCalfDeg);

            // Torso rotated directly from the prepared Attack-style upright torso.
            Color32[] torsoLayer = new Color32[PadW * PadH];
            BlitRotatedPart(attackTorsoTex, torsoLayer, PadW, PadH, TorsoLocalWaist, waistWorld, torsoCCWDeg);
            FillInteriorOnePixelHoles(torsoLayer, PadW, PadH);
            if (isSupine)
            {
                FlattenSupineBackCollarPeg(torsoLayer, PadW, PadH);
            }
            AlphaComposite(torsoLayer, charBuf);

            UnityEngine.Object.DestroyImmediate(attackTorsoTex);
            UnityEngine.Object.DestroyImmediate(attackPelvisTex);

            // Head: F1~F2 exact unrotated 0deg; F3~F6 tilted backward into own layer + crisp closed 1px face/hair outline.
            Vector2 neckAnchorWorld = TransformLocalToWorld(
                TorsoLocalNeck + new Vector2(0f, pose.HeadLift),
                TorsoLocalWaist,
                torsoCCWDeg,
                waistWorld) + pose.HeadNudge;

            if (Mathf.Abs(pose.HeadDeg) < 0.1f)
            {
                StampUnrotatedPartExact(parts["01_Head"], charBuf, PadW, PadH, HeadLocalBottomCenter, neckAnchorWorld);
            }
            else
            {
                float headCCWDeg = -pose.HeadDeg;
                Color32[] headLayer = new Color32[PadW * PadH];
                Texture2D closedEyeHead = BuildClosedEyeHeadTexture(parts["01_Head"]);
                BlitRotatedPart(closedEyeHead, headLayer, PadW, PadH, HeadLocalBottomCenter, neckAnchorWorld, headCCWDeg);
                UnityEngine.Object.DestroyImmediate(closedEyeHead);

                FillInteriorOnePixelHoles(headLayer, PadW, PadH);
                ExpandOutlineAroundColors(headLayer, PadW, PadH, expandSkin: true, expandTape: false, expandAll: false);
                AlphaComposite(headLayer, charBuf);
            }

            // Knife: either gripped in right hand (F1~F2) or detached & falling/landed (F3~F6).
            Vector2 rightElbowWorld = ComputeJointChild(rightShoulderWorld, ArmUpLocalShoulder, ArmUpLocalElbow, pose.RightArmUpDeg);
            Vector2 rightHandWorld = ComputeJointChild(rightElbowWorld, ArmLoLocalElbow, ArmLoLocalHand, pose.RightArmLoDeg);

            if (!pose.KnifeDetached)
            {
                BlitRotatedPart(parts["08_Knife"], charBuf, PadW, PadH, KnifeLocalGrip, rightHandWorld, pose.KnifeDeg);
            }
            else
            {
                Vector2 knifePos = new Vector2(pose.KnifeWorldPos.x + PadOffsetX, pose.KnifeWorldPos.y + PadOffsetY);
                BlitRotatedPart(parts["08_Knife"], knifeBuf, PadW, PadH, KnifeLocalGrip, knifePos, pose.KnifeDeg);
                if (pose.EnsureKnifeOutline)
                {
                    FillInteriorOnePixelHoles(knifeBuf, PadW, PadH);
                    AddKnifeBottomFloorOutline(knifeBuf, PadW, PadH);
                }
            }

            // Front right arm drawn cleanly with 1px inner separation outline over chest.
            Color32[] frontArmLayer = new Color32[PadW * PadH];
            BlitRotatedPart(parts["04_Arm_R_Upper"], frontArmLayer, PadW, PadH, ArmUpLocalShoulder, rightShoulderWorld, pose.RightArmUpDeg, PartFilter.StripBlackOutline);
            BlitRotatedPart(parts["05_Arm_R_Lower"], frontArmLayer, PadW, PadH, ArmLoLocalElbow, rightElbowWorld, pose.RightArmLoDeg, PartFilter.StripBlackOutline);
            BakeFrontRightArmVolumeAndOutline(frontArmLayer, PadW, PadH);
            AlphaComposite(frontArmLayer, charBuf);

            // Cleanup passes on character silhouette before detached elements.
            FillInteriorOnePixelHoles(charBuf, PadW, PadH);
            RepairExposedCharacterOutline(charBuf, PadW, PadH);
            // Trim isolated 1px hanging bottom whiskers (from rotated rasterization) before grounding.
            TrimBottomSinglePixelWhiskers(charBuf, PadW, PadH);
            FlattenBootBottomEdge(charBuf, PadW, PadH);

            // F1 hit sparks ahead of chest (2 separated 1~2px crimson dots #A31621).
            if (pose.HasHitSparks)
            {
                Vector2 chestFront = TransformLocalToWorld(new Vector2(21.5f, 15.0f), TorsoLocalWaist, torsoCCWDeg, waistWorld);
                int sx = Mathf.RoundToInt(chestFront.x);
                int sy = Mathf.RoundToInt(chestFront.y);
                PlotOpaquePixel(sparkBuf, PadW, PadH, sx + 2, sy + 2, ColSparkRed);
                PlotOpaquePixel(sparkBuf, PadW, PadH, sx + 3, sy + 2, ColSparkRed);
                PlotOpaquePixel(sparkBuf, PadW, PadH, sx + 4, sy - 2, ColSparkRed);
            }

            // Measure bounds on character + knife and compute clean shift into [0..63]x[0..63] with Y=0 floor contact.
            ComputeBounds(charBuf, PadW, PadH, out int cMinX, out int cMaxX, out int cMinY, out int cMaxY);
            ComputeBounds(knifeBuf, PadW, PadH, out int kMinX, out int kMaxX, out int kMinY, out int kMaxY);

            int combinedMinX = pose.KnifeDetached ? Mathf.Min(cMinX, kMinX) : cMinX;
            int combinedMaxX = pose.KnifeDetached ? Mathf.Max(cMaxX, kMaxX) : cMaxX;

            // Default alignment keeps PadOffsetX -> 0 so standing X coordinates match prompt directly when within [1..62].
            int shiftX = -PadOffsetX;
            int projectedMinX = combinedMinX + shiftX;
            int projectedMaxX = combinedMaxX + shiftX;

            if (projectedMinX < 1)
            {
                shiftX += (1 - projectedMinX);
            }
            else if (projectedMaxX > FrameWidth - 2)
            {
                shiftX -= (projectedMaxX - (FrameWidth - 2));
            }

            // Ground character bottom strictly at Y=0.
            int charShiftY = -cMinY;

            // Detached knife: F3 mid-air spinning (~4px above ground), F4~F6 seated visibly at Y=1 on floor line.
            int knifeShiftY = pose.KnifeDeg >= 110f
                ? charShiftY
                : (-kMinY + 1);

            Color32[] finalFrame = new Color32[FrameWidth * FrameHeight];
            ClearBuffer(finalFrame, new Color32(0, 0, 0, 0));

            ShiftAndComposite(charBuf, PadW, PadH, finalFrame, FrameWidth, FrameHeight, shiftX, charShiftY);
            if (pose.KnifeDetached)
            {
                ShiftAndComposite(knifeBuf, PadW, PadH, finalFrame, FrameWidth, FrameHeight, shiftX, knifeShiftY);
            }
            if (pose.HasHitSparks)
            {
                ShiftAndComposite(sparkBuf, PadW, PadH, finalFrame, FrameWidth, FrameHeight, shiftX, charShiftY);
            }

            // Final pass: verify lowest opaque pixel of entire finished 64x64 frame is Y=0.
            ComputeBounds(finalFrame, FrameWidth, FrameHeight, out int fMinX, out int fMaxX, out int fMinY, out int fMaxY);
            if (fMinY != 0)
            {
                Color32[] adjusted = new Color32[FrameWidth * FrameHeight];
                ShiftAndComposite(finalFrame, FrameWidth, FrameHeight, adjusted, FrameWidth, FrameHeight, 0, -fMinY);
                finalFrame = adjusted;
                ComputeBounds(finalFrame, FrameWidth, FrameHeight, out fMinX, out fMaxX, out fMinY, out fMaxY);
            }

            metrics = $"X=[{fMinX}..{fMaxX}] Y=[{fMinY}..{fMaxY}] W={fMaxX - fMinX + 1} H={fMaxY - fMinY + 1}";
            return finalFrame;
        }

        private static Texture2D BuildClosedEyeHeadTexture(Texture2D headTex)
        {
            Texture2D copy = new Texture2D(headTex.width, headTex.height, TextureFormat.RGBA32, false);
            copy.filterMode = FilterMode.Point;
            Color32[] px = headTex.GetPixels32();
            for (int i = 0; i < px.Length; i++)
            {
                if (px[i].a >= 128 && px[i].r >= 220 && px[i].g >= 220 && px[i].b >= 220)
                {
                    px[i] = ColSkinShadow;
                }
            }
            copy.SetPixels32(px);
            copy.Apply(false, false);
            return copy;
        }

        private static Vector2 SelectShoulderLocal(ShoulderMode mode)
        {
            switch (mode)
            {
                case ShoulderMode.Back: return TorsoLocalLeftShoulderBack;
                case ShoulderMode.Fwd: return TorsoLocalLeftShoulderFwd;
                default: return TorsoLocalLeftShoulderMid;
            }
        }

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
            int dstW,
            int dstH,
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

            float minX = float.MaxValue, maxX = float.MinValue;
            float minY = float.MaxValue, maxY = float.MinValue;

            for (int sy = 0; sy < srcH; sy++)
            {
                for (int sx = 0; sx < srcW; sx++)
                {
                    if (srcPx[sy * srcW + sx].a <= 128) continue;
                    Vector2 d = new Vector2(sx + 0.5f - localPivot.x, sy + 0.5f - localPivot.y);
                    float wx = worldPivot.x + (d.x * cos - d.y * sin);
                    float wy = worldPivot.y + (d.x * sin + d.y * cos);
                    if (wx < minX) minX = wx;
                    if (wx > maxX) maxX = wx;
                    if (wy < minY) minY = wy;
                    if (wy > maxY) maxY = wy;
                }
            }

            if (minX > maxX) return;

            int x0 = Mathf.Max(0, Mathf.FloorToInt(minX) - 1);
            int x1 = Mathf.Min(dstW - 1, Mathf.CeilToInt(maxX) + 1);
            int y0 = Mathf.Max(0, Mathf.FloorToInt(minY) - 1);
            int y1 = Mathf.Min(dstH - 1, Mathf.CeilToInt(maxY) + 1);

            for (int dy = y0; dy <= y1; dy++)
            {
                for (int dx = x0; dx <= x1; dx++)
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
                    if (filter == PartFilter.StripBlackOutline && IsNearOutline(c)) continue;

                    c.a = 255;
                    dst[dy * dstW + dx] = c;
                }
            }
        }

        private static void StampUnrotatedPartExact(Texture2D src, Color32[] dst, int dstW, int dstH, Vector2 localPivot, Vector2 worldPivot)
        {
            int srcW = src.width;
            int srcH = src.height;
            Color32[] srcPx = src.GetPixels32();

            int offsetX = Mathf.RoundToInt(worldPivot.x - localPivot.x);
            int offsetY = Mathf.RoundToInt(worldPivot.y - localPivot.y);

            for (int sy = 0; sy < srcH; sy++)
            {
                int dy = sy + offsetY;
                if (dy < 0 || dy >= dstH) continue;
                for (int sx = 0; sx < srcW; sx++)
                {
                    int dx = sx + offsetX;
                    if (dx < 0 || dx >= dstW) continue;
                    Color32 c = srcPx[sy * srcW + sx];
                    if (c.a <= 128) continue;
                    c.a = 255;
                    dst[dy * dstW + dx] = c;
                }
            }
        }

        private static Texture2D BuildAttackStyleTorsoTexture(Texture2D rawTorso, TorsoYawMode yawMode, bool supine)
        {
            int w = rawTorso.width;
            int h = rawTorso.height;
            Color32[] px = rawTorso.GetPixels32();
            Color32[] buf = new Color32[w * h];
            Array.Copy(px, buf, px.Length);

            int hemY = Mathf.RoundToInt(TorsoLocalWaist.y);
            int bodyTopY = Mathf.Min(h - 4, hemY + 13);

            // Clear pixels below bottom blouson hem row.
            for (int y = 0; y < hemY; y++)
                for (int x = 0; x < w; x++)
                    buf[y * w + x] = new Color32(0, 0, 0, 0);

            int[] leftX = new int[h];
            int[] rightX = new int[h];
            for (int y = 0; y < h; y++)
            {
                leftX[y] = w;
                rightX[y] = -1;
                for (int x = 0; x < w; x++)
                {
                    if (buf[y * w + x].a > 128)
                    {
                        if (x < leftX[y]) leftX[y] = x;
                        if (x > rightX[y]) rightX[y] = x;
                    }
                }
            }

            // Smooth back and front contours matching EnemyKnifeAttackBaker.BakeTorsoPitchYawDetails.
            for (int y = hemY + 1; y < bodyTopY; y++)
            {
                if (leftX[y] >= w || leftX[y - 1] >= w || leftX[y + 1] >= w) continue;
                if (leftX[y] < leftX[y - 1] && leftX[y] < leftX[y + 1]) leftX[y] = leftX[y - 1];
                if (leftX[y] > leftX[y - 1] && leftX[y] > leftX[y + 1]) leftX[y] = leftX[y - 1];
                if (rightX[y] > rightX[y - 1] && rightX[y] > rightX[y + 1]) rightX[y] = rightX[y - 1];
                if (rightX[y] < rightX[y - 1] && rightX[y] < rightX[y + 1]) rightX[y] = rightX[y - 1];
            }

            if (yawMode == TorsoYawMode.Neutral)
            {
                int targetNeutralRx = Mathf.RoundToInt(TorsoLocalWaist.x + 3.0f);
                for (int y = hemY; y <= bodyTopY; y++)
                {
                    int dy = y - hemY;
                    rightX[y] = (dy >= 12) ? (targetNeutralRx - 1) : targetNeutralRx;
                }
            }

            for (int y = hemY; y <= bodyTopY; y++)
            {
                if (leftX[y] >= w || rightX[y] < leftX[y]) continue;

                for (int x = 0; x < w; x++)
                    if (x < leftX[y] || x > rightX[y])
                        buf[y * w + x] = new Color32(0, 0, 0, 0);

                int lx = leftX[y];
                int rx = rightX[y];
                int dy = y - hemY;

                if (dy == 0)
                {
                    for (int x = lx; x <= rx; x++)
                        buf[y * w + x] = ColSeamOutline;
                    continue;
                }

                buf[y * w + lx] = ColSeamOutline;
                buf[y * w + rx] = ColSeamOutline;

                if (yawMode == TorsoYawMode.Open)
                {
                    int teeW = (dy >= 5 && dy <= 11) ? 3 : 2;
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

                        buf[y * w + x] = c;
                    }
                }
                else
                {
                    // Exact Enemy_Knife_Attack Neutral torso:
                    // 1px charcoal inner tee (#1E2026) + 2px crimson front lapel (#851A24 / #5E0F17) + 1px dark outline (#141215)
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

                        buf[y * w + x] = c;
                    }
                }
            }

            // Clear rows above bodyTopY and paint clean Stand-up Collar (세운 깃).
            for (int cy = bodyTopY + 1; cy < h; cy++)
                for (int x = 0; x < w; x++)
                    buf[cy * w + x] = new Color32(0, 0, 0, 0);

            int collarBaseLx = leftX[bodyTopY] < w ? leftX[bodyTopY] : Mathf.RoundToInt(TorsoLocalWaist.x - 2f);
            if (supine)
            {
                collarBaseLx += 1; // Keep flush inside back outline when lying on floor
            }

            int cY1 = bodyTopY + 1;
            int cY2 = bodyTopY + 2;
            if (cY2 < h && collarBaseLx + 3 < w)
            {
                buf[cY1 * w + collarBaseLx] = ColSeamOutline;
                buf[cY1 * w + (collarBaseLx + 1)] = ColJacketDark;
                buf[cY1 * w + (collarBaseLx + 2)] = ColJacketHi;
                buf[cY1 * w + (collarBaseLx + 3)] = ColSeamOutline;

                buf[cY2 * w + collarBaseLx] = ColSeamOutline;
                buf[cY2 * w + (collarBaseLx + 1)] = ColSeamOutline;
                buf[cY2 * w + (collarBaseLx + 2)] = ColSeamOutline;
            }

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.SetPixels32(buf);
            tex.Apply(false, false);
            return tex;
        }

        private static Texture2D BuildAttackStylePelvisTexture(Texture2D rawPelvis, Texture2D uprightTorso)
        {
            int w = rawPelvis.width;
            int h = rawPelvis.height;
            Color32[] dst = rawPelvis.GetPixels32();
            Color32[] torsoPx = uprightTorso.GetPixels32();

            int hemY = Mathf.RoundToInt(TorsoLocalWaist.y);
            int beltY = Mathf.RoundToInt(PelvisLocalBelt.y);

            int lx = w, rx = -1;
            for (int x = 0; x < w; x++)
            {
                if (torsoPx[hemY * w + x].a > 128)
                {
                    if (x < lx) lx = x;
                    if (x > rx) rx = x;
                }
            }

            if (lx < w && rx >= lx && beltY >= 0 && beltY < h)
            {
                for (int y = Mathf.Max(0, beltY - 4); y <= beltY; y++)
                {
                    int minAllowedX = (y == beltY) ? lx : (lx - 1);
                    for (int x = 0; x < w; x++)
                    {
                        if (x < minAllowedX || x > rx)
                            dst[y * w + x] = new Color32(0, 0, 0, 0);
                    }
                    if (y < beltY && minAllowedX >= 0 && dst[y * w + minAllowedX].a > 128)
                        dst[y * w + minAllowedX] = ColSeamOutline;
                }

                dst[beltY * w + lx] = ColSeamOutline;
                dst[beltY * w + rx] = ColSeamOutline;
                int buckleX1 = rx - 3;
                int buckleX2 = rx - 2;
                for (int x = lx + 1; x < rx; x++)
                {
                    dst[beltY * w + x] = (x == buckleX1 || x == buckleX2) ? ColSilverBuckle : ColBeltBase;
                }
            }

            Texture2D tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;
            tex.SetPixels32(dst);
            tex.Apply(false, false);
            return tex;
        }

        private static void BakeFrontRightArmVolumeAndOutline(Color32[] armBuf, int w, int h)
        {
            Color32[] copy = (Color32[])armBuf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (copy[idx].a >= 128) continue;

                    bool touchesArm = false;
                    for (int k = 0; k < 4; k++)
                    {
                        if (copy[(y + dy4[k]) * w + (x + dx4[k])].a >= 128)
                        {
                            touchesArm = true;
                            break;
                        }
                    }

                    if (touchesArm)
                    {
                        armBuf[idx] = ColSeamOutline;
                    }
                }
            }
        }

        private static void RepairExposedCharacterOutline(Color32[] buf, int w, int h)
        {
            Color32[] snapshot = (Color32[])buf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    Color32 c = snapshot[idx];
                    if (c.a < 128) continue;

                    bool exposedEdge = false;
                    for (int k = 0; k < 4; k++)
                    {
                        if (snapshot[(y + dy4[k]) * w + (x + dx4[k])].a < 128)
                        {
                            exposedEdge = true;
                            break;
                        }
                    }

                    if (!exposedEdge || IsNearOutline(c)) continue;

                    // Preserve bright knife highlights, skin (#D9A077), and bright wrist tape (#FF2A2A),
                    // otherwise ensure exposed perimeter holds 1px dark outline (#141215) where missing.
                    if (IsLightSteelOrWhite(c) || IsSkinColor(c) || IsWristTapeRed(c)) continue;

                    bool hasDarkNeighbor = false;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nb = snapshot[(y + dy4[k]) * w + (x + dx4[k])];
                        if (nb.a >= 128 && IsNearOutline(nb))
                        {
                            hasDarkNeighbor = true;
                            break;
                        }
                    }

                    if (!hasDarkNeighbor)
                    {
                        buf[idx] = ColOutline;
                    }
                }
            }
        }

        private static void FillInteriorOnePixelHoles(Color32[] buf, int w, int h)
        {
            Color32[] snapshot = (Color32[])buf.Clone();
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (snapshot[idx].a >= 128) continue;

                    Color32 up = snapshot[(y + 1) * w + x];
                    Color32 dn = snapshot[(y - 1) * w + x];
                    Color32 lf = snapshot[y * w + (x - 1)];
                    Color32 rt = snapshot[y * w + (x + 1)];

                    if (up.a >= 128 && dn.a >= 128 && lf.a >= 128 && rt.a >= 128)
                    {
                        buf[idx] = lf;
                    }
                }
            }
        }

        private static void FlattenSupineBackCollarPeg(Color32[] torsoBuf, int w, int h)
        {
            // When 02_Torso rotates horizontal (-88..-90 deg), the small pointy hoodie/collar tip
            // at the back shoulder hangs 2px lower than the flat back, lifting the supine body off Y=0.
            // Trim narrow bottom peg rows (width <= 5px) up to the main flat back contour.
            for (int pass = 0; pass < 2; pass++)
            {
                ComputeBounds(torsoBuf, w, h, out _, out _, out int minY, out _);
                if (minY >= h - 1) return;

                int rowCount = 0;
                for (int x = 0; x < w; x++)
                {
                    if (torsoBuf[minY * w + x].a >= 128) rowCount++;
                }

                if (rowCount > 7) break;

                for (int x = 0; x < w; x++)
                {
                    torsoBuf[minY * w + x] = new Color32(0, 0, 0, 0);
                }
            }
        }

        private static void AddKnifeBottomFloorOutline(Color32[] buf, int w, int h)
        {
            // Add crisp 1px dark outline (#141215) strictly under the horizontal blade/guard/hilt
            // so the dropped knife reads sharp and tapered rather than swelling into a blunt capsule.
            Color32[] snapshot = (Color32[])buf.Clone();
            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (snapshot[idx].a < 128) continue;
                    int belowIdx = (y - 1) * w + x;
                    if (snapshot[belowIdx].a < 128)
                    {
                        buf[belowIdx] = ColOutline;
                    }
                }
            }
        }

        private static void ExpandOutlineAroundColors(Color32[] buf, int w, int h, bool expandSkin, bool expandTape, bool expandAll)
        {
            Color32[] snapshot = (Color32[])buf.Clone();
            int[] dx4 = { -1, 1, 0, 0 };
            int[] dy4 = { 0, 0, -1, 1 };

            for (int y = 1; y < h - 1; y++)
            {
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = y * w + x;
                    if (snapshot[idx].a >= 128) continue;

                    bool shouldOutline = false;
                    for (int k = 0; k < 4; k++)
                    {
                        Color32 nb = snapshot[(y + dy4[k]) * w + (x + dx4[k])];
                        if (nb.a < 128) continue;
                        if (expandAll || (expandSkin && IsSkinColor(nb)) || (expandTape && IsWristTapeRed(nb)))
                        {
                            shouldOutline = true;
                            break;
                        }
                    }

                    if (shouldOutline)
                    {
                        buf[idx] = ColOutline;
                    }
                }
            }
        }

        private static bool IsSkinColor(Color32 c)
        {
            return c.r >= 190 && c.g >= 135 && c.g <= 185 && c.b >= 95 && c.b <= 145;
        }

        private static bool IsWristTapeRed(Color32 c)
        {
            return c.r >= 210 && c.g <= 70 && c.b <= 70;
        }

        private static void TrimBottomSinglePixelWhiskers(Color32[] buf, int w, int h)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                ComputeBounds(buf, w, h, out _, out _, out int minY, out _);
                if (minY >= h - 1) return;

                int removed = 0;
                for (int x = 1; x < w - 1; x++)
                {
                    int idx = minY * w + x;
                    if (buf[idx].a < 128) continue;
                    bool hasLeft = buf[minY * w + (x - 1)].a >= 128;
                    bool hasRight = buf[minY * w + (x + 1)].a >= 128;
                    if (!hasLeft && !hasRight)
                    {
                        buf[idx] = new Color32(0, 0, 0, 0);
                        removed++;
                    }
                }
                if (removed == 0) break;
            }
        }

        private static void FlattenBootBottomEdge(Color32[] buf, int w, int h)
        {
            int minY = h;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (buf[y * w + x].a >= 128 && y < minY)
                    {
                        minY = y;
                    }
                }
            }

            if (minY >= h) return;

            for (int x = 0; x < w; x++)
            {
                int idx = minY * w + x;
                if (buf[idx].a >= 128 && !IsLightSteelOrWhite(buf[idx]))
                {
                    buf[idx] = ColOutline;
                }
            }
        }

        private static bool IsNearOutline(Color32 c)
        {
            return c.r <= 34 && c.g <= 32 && c.b <= 36;
        }

        private static bool IsLightSteelOrWhite(Color32 c)
        {
            return c.r >= 175 && c.g >= 185 && c.b >= 195;
        }

        private static void PlotOpaquePixel(Color32[] buf, int w, int h, int x, int y, Color32 col)
        {
            if (x < 0 || x >= w || y < 0 || y >= h) return;
            buf[y * w + x] = col;
        }

        private static void ComputeBounds(Color32[] buf, int w, int h, out int minX, out int maxX, out int minY, out int maxY)
        {
            minX = w;
            maxX = -1;
            minY = h;
            maxY = -1;

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    if (buf[y * w + x].a < 128) continue;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                }
            }
        }

        private static void ShiftAndComposite(Color32[] src, int srcW, int srcH, Color32[] dst, int dstW, int dstH, int shiftX, int shiftY)
        {
            for (int sy = 0; sy < srcH; sy++)
            {
                int dy = sy + shiftY;
                if (dy < 0 || dy >= dstH) continue;
                for (int sx = 0; sx < srcW; sx++)
                {
                    int dx = sx + shiftX;
                    if (dx < 0 || dx >= dstW) continue;
                    Color32 c = src[sy * srcW + sx];
                    if (c.a < 128) continue;
                    c.a = 255;
                    dst[dy * dstW + dx] = c;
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

        private static void BlitFrameToSheet(Color32[] frame, Color32[] sheet, int dstOffsetX, int sheetWidth)
        {
            for (int y = 0; y < FrameHeight; y++)
            {
                for (int x = 0; x < FrameWidth; x++)
                {
                    sheet[y * sheetWidth + (dstOffsetX + x)] = frame[y * FrameWidth + x];
                }
            }
        }

        private static void ConfigureAndSliceDeathSheet(string assetPath)
        {
            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null)
            {
                Debug.LogError($"[EnemyKnifeDeathBaker] TextureImporter not found at {assetPath}");
                return;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = 64f;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.mipmapEnabled = false;
            importer.alphaIsTransparency = true;

            SpriteMetaData[] metas = new SpriteMetaData[FrameCount];
            for (int i = 0; i < FrameCount; i++)
            {
                metas[i] = new SpriteMetaData
                {
                    name = $"Enemy_Knife_Death_{i}",
                    rect = new Rect(i * FrameWidth, 0, FrameWidth, FrameHeight),
                    alignment = (int)SpriteAlignment.BottomCenter,
                    pivot = new Vector2(0.5f, 0f)
                };
            }

#pragma warning disable CS0618
            importer.spritesheet = metas;
#pragma warning restore CS0618
            EditorUtility.SetDirty(importer);
            importer.SaveAndReimport();
        }

        private static void BuildPreviewSheet(Color32[] sheetPixels)
        {
            int srcW = FrameWidth * FrameCount;
            int srcH = FrameHeight;
            int dstW = srcW * PreviewScale;
            int dstH = srcH * PreviewScale;

            Color32[] previewPixels = new Color32[dstW * dstH];
            ClearBuffer(previewPixels, new Color32(0x1E, 0x20, 0x28, 0xFF));

            // Alternating dark checkerboard per cell + 1px borders.
            for (int y = 0; y < dstH; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    int cellX = x / (FrameWidth * PreviewScale);
                    bool alt = (((x / 16) + (y / 16)) & 1) == 0;
                    Color32 bg = (cellX & 1) == 0
                        ? (alt ? new Color32(0x28, 0x2A, 0x34, 0xFF) : new Color32(0x22, 0x24, 0x2D, 0xFF))
                        : (alt ? new Color32(0x2E, 0x30, 0x3C, 0xFF) : new Color32(0x27, 0x29, 0x33, 0xFF));
                    previewPixels[y * dstW + x] = bg;
                }
            }

            // Ground line (Y=0 bottom, crisp 2px green rule so bottom outline stays visible).
            int groundRowTop = 1;
            for (int y = 0; y <= groundRowTop; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    previewPixels[y * dstW + x] = new Color32(0x2E, 0xD5, 0x73, 0xFF);
                }
            }

            int crownY = 54 * PreviewScale;
            for (int y = crownY; y < crownY + 2 && y < dstH; y++)
            {
                for (int x = 0; x < dstW; x++)
                {
                    if ((x / 8) % 2 == 0)
                    {
                        previewPixels[y * dstW + x] = new Color32(0xE8, 0x41, 0x48, 0xC0);
                    }
                }
            }

            // Frame separator lines.
            for (int f = 1; f < FrameCount; f++)
            {
                int sepX = f * FrameWidth * PreviewScale;
                for (int y = 0; y < dstH; y++)
                {
                    previewPixels[y * dstW + sepX] = new Color32(0x55, 0x5B, 0x6E, 0xFF);
                }
            }

            // Blit Nearest-Neighbor 4x pixels over guides.
            for (int sy = 0; sy < srcH; sy++)
            {
                for (int sx = 0; sx < srcW; sx++)
                {
                    Color32 c = sheetPixels[sy * srcW + sx];
                    if (c.a < 128) continue;
                    for (int py = 0; py < PreviewScale; py++)
                    {
                        int dy = sy * PreviewScale + py;
                        for (int px = 0; px < PreviewScale; px++)
                        {
                            int dx = sx * PreviewScale + px;
                            previewPixels[dy * dstW + dx] = c;
                        }
                    }
                }
            }

            // Top-left F1..F6 labels.
            for (int f = 0; f < FrameCount; f++)
            {
                int lx = f * FrameWidth * PreviewScale + 10;
                int ly = dstH - 22;
                DrawLabel(previewPixels, dstW, dstH, lx, ly, $"F{f + 1}", new Color32(0xF5, 0xF6, 0xFA, 0xFF), 3);
            }

            Texture2D preview = new Texture2D(dstW, dstH, TextureFormat.RGBA32, false);
            preview.filterMode = FilterMode.Point;
            preview.SetPixels32(previewPixels);
            preview.Apply(false, false);

            EnsureDirectoryExists(OutputPreviewPath);
            File.WriteAllBytes(ToAbsolutePath(OutputPreviewPath), preview.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(preview);
        }

        private static void DrawLabel(Color32[] buf, int w, int h, int x, int y, string text, Color32 color, int scale)
        {
            int cursorX = x;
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
                                int px = cursorX + col * scale + sx;
                                if (px < 0 || px >= w) continue;
                                buf[py * w + px] = color;
                            }
                        }
                    }
                }
                cursorX += 6 * scale;
            }
        }

        private static byte[] GetGlyph5x7(char c)
        {
            switch (c)
            {
                case 'F': return new byte[] { 0x1F, 0x10, 0x10, 0x1E, 0x10, 0x10, 0x10 };
                case '1': return new byte[] { 0x04, 0x0C, 0x04, 0x04, 0x04, 0x04, 0x0E };
                case '2': return new byte[] { 0x0E, 0x11, 0x01, 0x02, 0x04, 0x08, 0x1F };
                case '3': return new byte[] { 0x0E, 0x11, 0x01, 0x06, 0x01, 0x11, 0x0E };
                case '4': return new byte[] { 0x02, 0x06, 0x0A, 0x12, 0x1F, 0x02, 0x02 };
                case '5': return new byte[] { 0x1F, 0x10, 0x1E, 0x01, 0x01, 0x11, 0x0E };
                case '6': return new byte[] { 0x06, 0x08, 0x10, 0x1E, 0x11, 0x11, 0x0E };
                default:  return new byte[] { 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00 };
            }
        }

        private static Dictionary<string, Texture2D> LoadParts()
        {
            string[] names =
            {
                "01_Head",
                "02_Torso",
                "03_Pelvis",
                "04_Arm_R_Upper",
                "05_Arm_R_Lower",
                "06_Arm_L_Upper",
                "07_Arm_L_Lower",
                "08_Knife",
                "09_Leg_Front_Thigh",
                "10_Leg_Front_Calf",
                "11_Leg_Back_Thigh",
                "12_Leg_Back_Calf"
            };

            var dict = new Dictionary<string, Texture2D>(names.Length);
            foreach (string name in names)
            {
                string assetPath = $"{PartsDir}/{name}.png";
                string absPath = ToAbsolutePath(assetPath);
                if (!File.Exists(absPath))
                {
                    throw new FileNotFoundException($"Missing Enemy_Knife part PNG: {absPath}");
                }

                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                tex.filterMode = FilterMode.Point;
                tex.LoadImage(File.ReadAllBytes(absPath), false);
                dict[name] = tex;
            }
            return dict;
        }

        private static void ClearBuffer(Color32[] buf, Color32 color)
        {
            for (int i = 0; i < buf.Length; i++)
            {
                buf[i] = color;
            }
        }

        private static string ToAbsolutePath(string assetRelativePath)
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            return Path.GetFullPath(Path.Combine(projectRoot, assetRelativePath));
        }

        private static void EnsureDirectoryExists(string assetRelativePath)
        {
            string dir = Path.GetDirectoryName(ToAbsolutePath(assetRelativePath));
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }
}
