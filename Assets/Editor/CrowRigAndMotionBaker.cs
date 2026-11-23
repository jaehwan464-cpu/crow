using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEditor.U2D.Sprites;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    public static class CrowRigAndMotionBaker
    {
        private const string PartsFolder = "Assets/Sprites/CROW";
        private const string SheetsFolder = "Assets/Sprites/CROW/Sheets";
        private const string AnimationsFolder = "Assets/Animations/CROW";
        private const float PixelsPerUnit = 64f;
        private const float SheetPixelsPerUnit = 32f;
        private const int FrameSize = 64;

        private struct PartPose
        {
            public float torsoAngle;
            public float torsoOffsetX;
            public float torsoOffsetY;
            public float headAngle;

            // Anatomical 2-stage right arm:
            // rightUpperArmAngle: 0 = straight down (-Y), +90 = horizontal forward (+X), -90 = horizontal back (-X)
            // rightElbowBend: 0 = 100% straight collinear arm, +80 = 80 deg forward bend
            public float rightUpperArmAngle;
            public float rightElbowBend;

            // Anatomical 2-stage left combat arm:
            public float leftUpperArmAngle;
            public float leftElbowBend;

            // Anatomical 2-stage right leg:
            // rightThighAngle: 0 = straight down (-Y), +90 = horizontal forward (+X), -60 = extended back
            // rightKneeBend: 0 = 100% straight collinear leg, -90 = 90 deg knee bend
            public float rightThighAngle;
            public float rightKneeBend;

            // Anatomical 2-stage left leg:
            public float leftThighAngle;
            public float leftKneeBend;

            // Katana world angle (0 = horizontal forward +X, +45 = upward diagonal, +180 = horizontal back -X)
            public float katanaWorldAngle;

            // Optional exact bottom-up ground clearance override relative to ground row y_top=62 (y_unity=1)
            public bool overrideGroundClearance;
            public int groundClearancePx;
        }

        private struct MotionSpec
        {
            public string name;
            public bool isCombat;
            public bool isLoop;
            public bool bakeFromRig;
            public float fps;
            public PartPose[] frames;
        }

        private struct PartPivots
        {
            public Vector2 torso;
            public Vector2 head;

            public Vector2 rightUpperArm;
            public Vector2 rightForearm;
            public Vector2 rightHandGrip;

            public Vector2 leftUpperArm;
            public Vector2 leftForearm;
            public Vector2 leftHandTip;

            public Vector2 rightThigh;
            public Vector2 rightCalf;
            public Vector2 rightAnkle;

            public Vector2 leftThigh;
            public Vector2 leftCalf;
            public Vector2 leftAnkle;

            public Vector2 katana;

            // Measured rest angles (in degrees from straight down -Y, positive = CCW/+X)
            public float restRightUpperArm;
            public float restRightForearm;
            public float restLeftUpperArm;
            public float restLeftForearm;
            public float restRightThigh;
            public float restRightCalf;
            public float restLeftThigh;
            public float restLeftCalf;
        }

        [MenuItem("Tools/CROW/Bake All CROW Motions & Animator")]
        public static void RunAllMenu()
        {
            RunAll();
        }

        [MenuItem("Tools/CROW/Bake CROW_Run Only")]
        public static void BakeRunOnlyMenu()
        {
            BakeRunOnly();
        }

        public static string BakeRunOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            CrowImportSetup.ApplyImportSettings(false);
            PartPivots pivots = ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            MotionSpec[] runSpecs = BuildMotionSpecs().Where(m => m.name == "CROW_Run").ToArray();
            AssetDatabase.Refresh();

            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Run.png"));
            AssetDatabase.Refresh();

            UpdateSingleAnimationClip(runSpecs[0]);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = "[CrowRigAndMotionBaker] Baked CROW_Run.png (512x64, 8 frames), sliced sprites, and updated CROW_Run.anim (16 FPS) only.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_Air Only")]
        public static void BakeCrowAirOnlyMenu()
        {
            BakeCrowAirOnly();
        }

        public static string BakeCrowAirOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            PartPivots pivots = ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            MotionSpec[] airSpecs = BuildMotionSpecs()
                .Where(m => m.name == "CROW_Air")
                .ToArray();

            BakeAllSheets(airSpecs, pivots);
            AssetDatabase.Refresh();

            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Air.png"), 64f);
            AssetDatabase.Refresh();

            UpdateSingleAnimationClip(airSpecs[0]);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = "[CrowRigAndMotionBaker] Baked CROW_Air.png (64x64, 1 frame, Air_2 pose) at PPU=32 without modifying scene or scripts.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_Slash_1 Only")]
        public static void BakeSlash1OnlyMenu()
        {
            BakeSlash1Only();
        }

        public static string BakeSlash1Only()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec[] allSpecs = BuildMotionSpecs();
            var clips = new Dictionary<string, AnimationClip>();
            foreach (string clipName in new[] { "CROW_Idle", "CROW_Run", "CROW_Air" })
            {
                var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimationsFolder}/{clipName}.anim");
                if (existing != null) clips[clipName] = existing;
            }

            // Slice & clip all 3 directional body slash sheets (PPU=32, pivot Y=2/64 matching Idle/Run/Air)
            foreach (string slashName in new[] { "CROW_Slash_1", "CROW_Slash_Up", "CROW_Slash_Down" })
            {
                ConfigureAndSliceSheetFile(
                    Path.GetFullPath($"{SheetsFolder}/{slashName}.png"),
                    SheetPixelsPerUnit,
                    96,
                    new Vector2(0.3333333f, 2.0f / FrameSize)
                );
                AssetDatabase.Refresh();
                clips[slashName] = UpdateSingleAnimationClip(allSpecs.First(m => m.name == slashName));
            }

            // Slice & clip 360° rotatable mega pixel VFX sheet (128x96, PPU=32, pivot=(0.25, 0.5) on chest/shoulder)
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_Slash_VFX.png"),
                SheetPixelsPerUnit,
                128,
                new Vector2(0.25f, 0.5f),
                96
            );
            AssetDatabase.Refresh();
            UpdateSingleAnimationClip(allSpecs.First(m => m.name == "CROW_Slash_VFX"));

            BuildOrUpdateAnimatorController(clips);

            // Bind CROW_Slash_VFX sprites cleanly onto PlayerAttack in active scene
            Sprite[] vfxSprites = AssetDatabase.LoadAllAssetsAtPath($"{SheetsFolder}/CROW_Slash_VFX.png")
                .OfType<Sprite>()
                .OrderBy(s =>
                {
                    int idx = s.name.LastIndexOf('_');
                    return (idx >= 0 && int.TryParse(s.name.Substring(idx + 1), out int n)) ? n : 0;
                })
                .ToArray();

            var playerObj = GameObject.FindGameObjectWithTag("Player") ?? GameObject.Find("Player_CROW");
            if (playerObj != null)
            {
                var playerAttack = playerObj.GetComponent<CROW.Player.PlayerAttack>();
                if (playerAttack != null)
                {
                    var so = new SerializedObject(playerAttack);
                    SerializedProperty prop = so.FindProperty("slashVfxFrames");
                    if (prop != null)
                    {
                        prop.arraySize = vfxSprites.Length;
                        for (int i = 0; i < vfxSprites.Length; i++)
                        {
                            prop.GetArrayElementAtIndex(i).objectReferenceValue = vfxSprites[i];
                        }
                    }
                    SerializedProperty fpsProp = so.FindProperty("slashVfxFps");
                    if (fpsProp != null) fpsProp.floatValue = 28f;
                    SerializedProperty offProp = so.FindProperty("slashVfxOffset");
                    if (offProp != null) offProp.floatValue = -0.15f;
                    so.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(playerAttack);
                }
                EditorSceneManager.MarkSceneDirty(playerObj.scene);
                EditorSceneManager.SaveOpenScenes();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Baked 3-dir slash clips (CROW_Slash_1, CROW_Slash_Up, CROW_Slash_Down @ 16 FPS), CROW_Slash_VFX ({vfxSprites.Length} frames @ 24 FPS), updated CROW_Animator.controller, and wired PlayerAttack.slashVfxFrames.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake Extra Basic Slash Motions & VFX")]
        public static void BakeExtraBasicSlashesMenu()
        {
            Debug.Log(BakeExtraBasicSlashes());
        }

        public static string BakeExtraBasicSlashes()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec[] allSpecs = BuildMotionSpecs();
            var clips = new Dictionary<string, AnimationClip>();

            foreach (string slashName in new[] { "CROW_Slash_2", "CROW_Slash_3", "CROW_Slash_4" })
            {
                ConfigureAndSliceSheetFile(
                    Path.GetFullPath($"{SheetsFolder}/{slashName}.png"),
                    SheetPixelsPerUnit,
                    96,
                    new Vector2(0.3333333f, 2.0f / FrameSize)
                );
                AssetDatabase.Refresh();
                clips[slashName] = UpdateSingleAnimationClip(allSpecs.First(m => m.name == slashName));
            }

            foreach (string vfxName in new[] { "CROW_Thrust_VFX", "CROW_HorizSlash_VFX" })
            {
                ConfigureAndSliceSheetFile(
                    Path.GetFullPath($"{SheetsFolder}/{vfxName}.png"),
                    SheetPixelsPerUnit,
                    128,
                    new Vector2(0.25f, 0.5f),
                    96
                );
                AssetDatabase.Refresh();
            }

            BuildOrUpdateAnimatorController(clips);

            Sprite[] LoadOrderedVfx(string sheetName) =>
                AssetDatabase.LoadAllAssetsAtPath($"{SheetsFolder}/{sheetName}.png")
                    .OfType<Sprite>()
                    .OrderBy(s =>
                    {
                        int idx = s.name.LastIndexOf('_');
                        return (idx >= 0 && int.TryParse(s.name.Substring(idx + 1), out int n)) ? n : 0;
                    })
                    .ToArray();

            Sprite[] stdVfx = LoadOrderedVfx("CROW_Slash_VFX");
            Sprite[] thrustVfx = LoadOrderedVfx("CROW_Thrust_VFX");
            Sprite[] horizVfx = LoadOrderedVfx("CROW_HorizSlash_VFX");

            void WireAttackVfxProps(CROW.Player.PlayerAttack pa)
            {
                if (pa == null) return;
                var so = new SerializedObject(pa);
                void SetFrames(string propName, Sprite[] frames)
                {
                    SerializedProperty prop = so.FindProperty(propName);
                    if (prop == null) return;
                    prop.arraySize = frames.Length;
                    for (int i = 0; i < frames.Length; i++)
                    {
                        prop.GetArrayElementAtIndex(i).objectReferenceValue = frames[i];
                    }
                }
                if (stdVfx.Length > 0) SetFrames("slashVfxFrames", stdVfx);
                SetFrames("thrustVfxFrames", thrustVfx);
                SetFrames("horizSlashVfxFrames", horizVfx);
                so.ApplyModifiedPropertiesWithoutUndo();
            }

            string playerPrefabPath = "Assets/Prefabs/Player_CROW.prefab";
            var prefabRoot = PrefabUtility.LoadPrefabContents(playerPrefabPath);
            if (prefabRoot != null)
            {
                try
                {
                    WireAttackVfxProps(prefabRoot.GetComponentInChildren<CROW.Player.PlayerAttack>(true));
                    PrefabUtility.SaveAsPrefabAsset(prefabRoot, playerPrefabPath);
                }
                finally
                {
                    PrefabUtility.UnloadPrefabContents(prefabRoot);
                }
            }

            var playerObj = GameObject.FindGameObjectWithTag("Player") ?? GameObject.Find("Player_CROW");
            if (playerObj != null)
            {
                var pa = playerObj.GetComponent<CROW.Player.PlayerAttack>();
                WireAttackVfxProps(pa);
                if (pa != null) EditorUtility.SetDirty(pa);
                EditorSceneManager.MarkSceneDirty(playerObj.scene);
                EditorSceneManager.SaveOpenScenes();
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return $"[CrowRigAndMotionBaker] Baked CROW_Slash_2/3/4, CROW_Thrust_VFX ({thrustVfx.Length}), CROW_HorizSlash_VFX ({horizVfx.Length}), updated CROW_Animator.controller & PlayerAttack!";
        }

        [MenuItem("Tools/CROW/Bake CROW_DashSlash Only")]
        public static void BakeDashSlashOnlyMenu()
        {
            BakeDashSlashOnly();
        }

        public static string BakeDashSlashOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec dashSpec = BuildMotionSpecs().First(m => m.name == "CROW_DashSlash");
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_DashSlash.png"),
                SheetPixelsPerUnit,
                96,
                new Vector2(0.3333333f, 2.0f / FrameSize)
            );
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_DashSlash"] = UpdateSingleAnimationClip(dashSpec)
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Sliced CROW_DashSlash.png (384x64, 4x 96x64, PPU={SheetPixelsPerUnit}, Point, Uncompressed, pivot=(0.3333333, {2.0f / FrameSize:F5})), updated CROW_DashSlash.anim (16 FPS, Loop=false), and wired CROW_DashSlash (AttackDir=3) into CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_Death Only")]
        public static void BakeDeathOnlyMenu()
        {
            BakeDeathOnly();
        }

        public static string BakeDeathOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec deathSpec = BuildMotionSpecs().First(m => m.name == "CROW_Death");
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_Death.png"),
                SheetPixelsPerUnit,
                96,
                new Vector2(0.3333333f, 2.0f / FrameSize)
            );
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_Death"] = UpdateSingleAnimationClip(deathSpec)
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Sliced CROW_Death.png (480x64, 5x 96x64, PPU={SheetPixelsPerUnit}, Point, Uncompressed, pivot=(0.3333333, {2.0f / FrameSize:F5})), updated CROW_Death.anim (14 FPS, Loop=false), and wired CROW_Death into CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_Slide Only")]
        public static void BakeSlideOnlyMenu()
        {
            BakeSlideOnly();
        }

        public static string BakeSlideOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec slideSpec = BuildMotionSpecs().First(m => m.name == "CROW_Slide");
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_Slide.png"),
                SheetPixelsPerUnit,
                96,
                new Vector2(0.3333333f, 2.0f / FrameSize)
            );
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_Slide"] = UpdateSingleAnimationClip(slideSpec)
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Sliced CROW_Slide.png (480x64, 5x 96x64, PPU={SheetPixelsPerUnit}, Point, Uncompressed, pivot=(0.3333333, {2.0f / FrameSize:F5})), updated CROW_Slide.anim (16 FPS, Loop=false), and wired CROW_Slide into CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_WallSlide Only")]
        public static void BakeWallSlideOnlyMenu()
        {
            BakeWallSlideOnly();
        }

        public static string BakeWallSlideOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec wallSlideSpec = BuildMotionSpecs().First(m => m.name == "CROW_WallSlide");
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_WallSlide.png"),
                SheetPixelsPerUnit,
                FrameSize,
                new Vector2(0.5f, 2.0f / FrameSize)
            );
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_WallSlide"] = UpdateSingleAnimationClip(wallSlideSpec)
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Sliced CROW_WallSlide.png (192x64, 3x 64x64, PPU={SheetPixelsPerUnit}, Point, Uncompressed, pivot=(0.5, {2.0f / FrameSize:F5})), updated CROW_WallSlide.anim (12 FPS, Loop=true), and wired CROW_WallSlide into CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_WallJump Only")]
        public static void BakeWallJumpOnlyMenu()
        {
            BakeWallJumpOnly();
        }

        public static string BakeWallJumpOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec wallJumpSpec = BuildMotionSpecs().First(m => m.name == "CROW_WallJump");
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_WallJump.png"),
                SheetPixelsPerUnit,
                FrameSize,
                new Vector2(0.5f, 2.0f / FrameSize)
            );
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_WallJump"] = UpdateSingleAnimationClip(wallJumpSpec)
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Sliced CROW_WallJump.png (256x64, 4x 64x64, PPU={SheetPixelsPerUnit}, Point, Uncompressed, pivot=(0.5, {2.0f / FrameSize:F5})), updated CROW_WallJump.anim (16 FPS, Loop=false), and wired CROW_WallJump into CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Bake CROW_Crouch Only")]
        public static void BakeCrouchOnlyMenu()
        {
            BakeCrouchOnly();
        }

        public static string BakeCrouchOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            MotionSpec crouchSpec = BuildMotionSpecs().First(m => m.name == "CROW_Crouch");
            ConfigureAndSliceSheetFile(
                Path.GetFullPath($"{SheetsFolder}/CROW_Crouch.png"),
                SheetPixelsPerUnit,
                FrameSize,
                new Vector2(0.5f, 2.0f / FrameSize)
            );
            AssetDatabase.Refresh();

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_Crouch"] = UpdateSingleAnimationClip(crouchSpec)
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Sliced CROW_Crouch.png (128x64, 2x 64x64, PPU={SheetPixelsPerUnit}, Point, Uncompressed, pivot=(0.5, {2.0f / FrameSize:F5})), updated CROW_Crouch.anim (12 FPS, Loop=false), and wired CROW_Crouch into CROW_Animator.controller.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Wire CROW_Land Animator Only")]
        public static void WireLandAnimatorOnlyMenu()
        {
            Debug.Log(WireLandAnimatorOnly());
        }

        public static string WireLandAnimatorOnly()
        {
            var landClip = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimationsFolder}/CROW_Land.anim");
            if (landClip == null) throw new InvalidOperationException("Missing CROW_Land.anim");
            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_Land"] = landClip
            };
            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            return "[CrowRigAndMotionBaker] Wired CROW_Land into CROW_Animator.controller cleanly.";
        }

        [MenuItem("Tools/CROW/Bake CROW_Jump & CROW_Fall Only")]
        public static void BakeAirMotionsOnlyMenu()
        {
            BakeAirMotionsOnly();
        }

        public static string BakeAirMotionsOnly()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            // Apply pivots cleanly without modifying any source PNG pixels
            PartPivots pivots = ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            MotionSpec[] airSpecs = BuildMotionSpecs()
                .Where(m => m.name == "CROW_Jump" || m.name == "CROW_Fall")
                .ToArray();

            BakeAllSheets(airSpecs, pivots);
            AssetDatabase.Refresh();

            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Jump.png"), 64f);
            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Fall.png"), 64f);
            AssetDatabase.Refresh();

            foreach (MotionSpec spec in airSpecs)
            {
                UpdateSingleAnimationClip(spec);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = "[CrowRigAndMotionBaker] Baked CROW_Jump.png (192x64, 14 FPS) & CROW_Fall.png (192x64, 12 FPS, Loop) at PPU=64 without modifying scene or scripts.";
            Debug.Log(summary);
            return summary;
        }

        [MenuItem("Tools/CROW/Setup Playable Sheathed Player (Idle & Run)")]
        public static void SetupPlayableSheathedPlayerMenu()
        {
            SetupPlayableSheathedPlayer();
        }

        public static string SetupPlayableSheathedPlayer()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            AssetDatabase.Refresh();

            CrowImportSetup.ApplyImportSettings(false);
            ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Idle.png"));
            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Run.png"));
            ConfigureAndSliceSheetFile(Path.GetFullPath($"{SheetsFolder}/CROW_Air.png"));
            AssetDatabase.Refresh();

            MotionSpec[] motions = BuildMotionSpecs();
            MotionSpec idleSpec = motions.First(m => m.name == "CROW_Idle");
            MotionSpec runSpec = motions.First(m => m.name == "CROW_Run");
            MotionSpec airSpec = motions.First(m => m.name == "CROW_Air");

            var clips = new Dictionary<string, AnimationClip>
            {
                ["CROW_Idle"] = UpdateSingleAnimationClip(idleSpec),
                ["CROW_Run"] = UpdateSingleAnimationClip(runSpec),
                ["CROW_Air"] = UpdateSingleAnimationClip(airSpec)
            };

            BuildOrUpdateAnimatorController(clips);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string sceneResult = ConnectScenePlayerToSheathedAnimator();
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Configured CROW_Idle ({idleSpec.fps} FPS), CROW_Run ({runSpec.fps} FPS, Loop) & CROW_Air ({airSpec.fps} FPS, Loop) at PPU={SheetPixelsPerUnit}, rebuilt CROW_Animator.controller (Speed + IsGrounded), {sceneResult}";
            Debug.Log(summary);
            return summary;
        }

        private static string ConnectScenePlayerToSheathedAnimator()
        {
            GameObject player = GameObject.FindGameObjectWithTag("Player") ?? GameObject.Find("Player_CROW");
            if (player == null)
                throw new InvalidOperationException("Player GameObject not found in active scene.");

            // Disable placeholder primitive quad visuals under VisualRoot while keeping VisualRoot Transform intact
            Transform visualRoot = player.transform.Find("VisualRoot");
            if (visualRoot != null)
            {
                foreach (string placeholderName in new[] { "Body", "CrowScarf", "EyeVisor", "Weapon_Katana" })
                {
                    Transform child = visualRoot.Find(placeholderName);
                    if (child != null && child.gameObject.activeSelf)
                    {
                        child.gameObject.SetActive(false);
                    }
                }
            }

            // Load default CROW_Idle_0 sprite and CROW_Animator controller
            string idleSheetPath = ResolveAssetPathCaseInsensitive($"{SheetsFolder}/CROW_Idle.png");
            Sprite idleFrame0 = AssetDatabase.LoadAllAssetsAtPath(idleSheetPath)
                .OfType<Sprite>()
                .FirstOrDefault(s => s.name == "CROW_Idle_0")
                ?? AssetDatabase.LoadAllAssetsAtPath(idleSheetPath).OfType<Sprite>().FirstOrDefault();

            var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>($"{AnimationsFolder}/CROW_Animator.controller");

            var sr = player.GetComponent<SpriteRenderer>();
            if (sr == null) sr = player.AddComponent<SpriteRenderer>();
            sr.sprite = idleFrame0;
            var accentMat = AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Player/M_PlayerCrow_SpriteVisor.mat");
            if (accentMat != null) sr.sharedMaterial = accentMat;
            sr.sortingLayerName = "Default";
            sr.sortingOrder = 10;
            sr.flipX = false;
            sr.enabled = true;

            var anim = player.GetComponent<Animator>();
            if (anim == null) anim = player.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.updateMode = AnimatorUpdateMode.Normal;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.enabled = true;

            // Align Player_CROW on Floor_02 at the Physics2D resting contact height (0.02m) so Edit & Play match flush
            Vector3 pPos = player.transform.position;
            if (Mathf.Abs(pPos.y) < 0.1f)
            {
                player.transform.position = new Vector3(pPos.x, 0.02f, pPos.z);
            }

            // Keep overhead Feather UI above the enlarged character helmet (1.84m tall at PPU=32)
            Transform healthUi = player.transform.Find("PlayerHealth_FeatherUI");
            if (healthUi != null)
            {
                healthUi.localPosition = new Vector3(0f, 2.28f, 0f);
            }

            EditorUtility.SetDirty(player);
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.IsValid())
            {
                EditorSceneManager.MarkSceneDirty(activeScene);
                EditorSceneManager.SaveOpenScenes();
            }

            return $"wired Player '{player.name}' (Sprite={(idleFrame0 != null ? idleFrame0.name : "null")}, Controller={(controller != null ? controller.name : "null")}) and saved scene.";
        }

        [MenuItem("Tools/CROW/Bake CROW_Run_Combat & Animator")]
        public static void BakeRunCombatOnlyMenu()
        {
            BakeRunCombatOnly();
        }

        public static string BakeRunCombatOnly()
        {
            return SetupPlayableSheathedPlayer();
        }

        public static string RunAll()
        {
            EnsureFolder(SheetsFolder);
            EnsureFolder(AnimationsFolder);
            CleanupLegacyDashAssets();
            AssetDatabase.Refresh();

            // Ensure all PNGs in Assets/Sprites/CROW have base Sprite/Point/PPU=64 settings
            CrowImportSetup.ApplyImportSettings(false);

            // 1. Compute pixel-bound pivots & anatomical rest angles for all 2-stage parts
            PartPivots pivots = ComputeAndApplyPartPivots();
            AssetDatabase.Refresh();

            // 2. Define all 9 motions (8 rigged + 1 Python silhouette-synthesized CROW_Roll)
            MotionSpec[] motions = BuildMotionSpecs();

            // 3. Bake rigged motion sprite sheets + Katana ZERO smears/sparks
            BakeAllSheets(motions, pivots);
            AssetDatabase.Refresh();

            // 4. Configure and slice all sheets in Assets/Sprites/CROW/Sheets/ (including CROW_Roll.png)
            ConfigureAndSliceAllSheets();
            AssetDatabase.Refresh();

            // 5. Generate 9 AnimationClips + CROW_Animator.controller (with TriggerRoll)
            GenerateAnimationsAndController(motions);
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            string summary = $"[CrowRigAndMotionBaker] Completed Katana ZERO v3 overhaul: {motions.Length} sheets sliced, smears/sparks rendered, CROW_Roll integrated with TriggerRoll.";
            Debug.Log(summary);
            return summary;
        }

        private static void CleanupLegacyDashAssets()
        {
            string dashSheetAsset = $"{SheetsFolder}/CROW_Dash.png";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(dashSheetAsset) != null)
            {
                AssetDatabase.DeleteAsset(dashSheetAsset);
            }
            string dashFull = Path.GetFullPath(dashSheetAsset);
            if (File.Exists(dashFull)) File.Delete(dashFull);
            if (File.Exists(dashFull + ".meta")) File.Delete(dashFull + ".meta");

            string dashAnimAsset = $"{AnimationsFolder}/CROW_Dash.anim";
            if (AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(dashAnimAsset) != null)
            {
                AssetDatabase.DeleteAsset(dashAnimAsset);
            }
            string dashAnimFull = Path.GetFullPath(dashAnimAsset);
            if (File.Exists(dashAnimFull)) File.Delete(dashAnimFull);
            if (File.Exists(dashAnimFull + ".meta")) File.Delete(dashAnimFull + ".meta");
        }

        private static void EnsureFolder(string assetFolderPath)
        {
            string[] parts = assetFolderPath.Split('/');
            string current = parts[0];
            for (int i = 1; i < parts.Length; i++)
            {
                string next = current + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(next))
                {
                    AssetDatabase.CreateFolder(current, parts[i]);
                }
                current = next;
            }
        }

        private static Texture2D LoadRawPng(string assetPath)
        {
            string fullPath = Path.GetFullPath(assetPath);
            byte[] bytes = File.ReadAllBytes(fullPath);
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            tex.LoadImage(bytes, false);
            return tex;
        }

        private static Vector2Int GetOpaqueBoundsY(Color32[] pixels, int w, int h, int xMinFilter = 0, int xMaxFilter = -1)
        {
            if (xMaxFilter < 0) xMaxFilter = w - 1;
            int minY = h, maxY = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = xMinFilter; x <= xMaxFilter; x++)
                {
                    if (pixels[y * w + x].a > 0)
                    {
                        if (y < minY) minY = y;
                        if (y > maxY) maxY = y;
                    }
                }
            }
            return new Vector2Int(minY, maxY);
        }

        private static float AverageOpaqueXInRowRange(Color32[] pixels, int w, int h, int yStart, int yEnd, int xMinFilter = 0, int xMaxFilter = -1)
        {
            if (xMaxFilter < 0) xMaxFilter = w - 1;
            yStart = Mathf.Clamp(yStart, 0, h - 1);
            yEnd = Mathf.Clamp(yEnd, 0, h - 1);
            double sumX = 0;
            int count = 0;
            for (int y = yStart; y <= yEnd; y++)
            {
                for (int x = xMinFilter; x <= xMaxFilter; x++)
                {
                    if (pixels[y * w + x].a > 0)
                    {
                        sumX += x + 0.5;
                        count++;
                    }
                }
            }
            return count > 0 ? (float)(sumX / count) : w * 0.5f;
        }

        private static float CalcRestAngleFromDown(Vector2 topPivot, Vector2 bottomJoint)
        {
            Vector2 v = bottomJoint - topPivot;
            // Straight down is (0, -1). Angle from (0, -1) with +X as +90 deg:
            return Mathf.Atan2(v.x, -v.y) * Mathf.Rad2Deg;
        }

        private static PartPivots ComputeAndApplyPartPivots()
        {
            var pivots = new PartPivots();

            // Torso pelvis center pivot (core x in [22..36])
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/Torso_EmptyScabbard.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h, 22, 36);
                float cx = AverageOpaqueXInRowRange(px, w, h, yb.x, yb.x + 2, 22, 36);
                pivots.torso = new Vector2(cx / w, (yb.x + 0.5f) / h);
            }

            // Head neck bottom pivot
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/Head.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float cx = AverageOpaqueXInRowRange(px, w, h, yb.x, yb.x + 1);
                pivots.head = new Vector2(cx / w, (yb.x + 0.5f) / h);
            }

            // Exact Shoulder_XY (22.5, 16.5 top-left -> 22.5, 47.5 bottom-left) and Elbow_XY (19.5, 25.0 top-left -> 19.5, 39.0 bottom-left)
            // traced directly from crow_clean_64.png 64x64 coordinate space so RightUpperArm and RightForearm weld with 0px offset error:
            pivots.rightUpperArm = new Vector2(22.5f / FrameSize, (FrameSize - 16.5f) / FrameSize);
            pivots.rightForearm = new Vector2(19.5f / FrameSize, (FrameSize - 25.0f) / FrameSize);

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/RightForearm.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float hx = AverageOpaqueXInRowRange(px, w, h, yb.x + 2, yb.x + 4);
                pivots.rightHandGrip = new Vector2(hx / w, (yb.x + 3.5f) / h);
            }

            // LeftUpperArm_Combat & LeftForearm_Combat: exact LeftShoulder_XY (35.5, 20.5 -> 35.5, 43.5) and LeftElbow_XY (38.0, 26.5 -> 38.0, 37.5)
            pivots.leftUpperArm = new Vector2(35.5f / FrameSize, (FrameSize - 20.5f) / FrameSize);
            pivots.leftForearm = new Vector2(38.0f / FrameSize, (FrameSize - 26.5f) / FrameSize);

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/LeftForearm_Combat.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float lx = AverageOpaqueXInRowRange(px, w, h, yb.x + 1, yb.x + 3);
                pivots.leftHandTip = new Vector2(lx / w, (yb.x + 2.5f) / h);
            }

            // RightThigh & RightCalf
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/RightThigh.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float hx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.rightThigh = new Vector2(hx / w, (yb.y - 3.0f) / h);
            }

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/RightCalf.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float kx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.rightCalf = new Vector2(kx / w, (yb.y - 3.0f) / h);

                // Measure tibial shaft center above boot toe (yb.x + 5 .. yb.x + 7)
                float ax = AverageOpaqueXInRowRange(px, w, h, yb.x + 5, yb.x + 7);
                pivots.rightAnkle = new Vector2(ax / w, (yb.x + 6.0f) / h);
            }

            // LeftThigh & LeftCalf
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/LeftThigh.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float hx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.leftThigh = new Vector2(hx / w, (yb.y - 3.0f) / h);
            }

            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/LeftCalf.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                Vector2Int yb = GetOpaqueBoundsY(px, w, h);
                float kx = AverageOpaqueXInRowRange(px, w, h, yb.y - 4, yb.y - 2);
                pivots.leftCalf = new Vector2(kx / w, (yb.y - 3.0f) / h);

                // Measure tibial shaft center above boot toe (yb.x + 5 .. yb.x + 7)
                float ax = AverageOpaqueXInRowRange(px, w, h, yb.x + 5, yb.x + 7);
                pivots.leftAnkle = new Vector2(ax / w, (yb.x + 6.0f) / h);
            }

            // Katana_Drawn (handle grip center pivot right behind tsuba)
            using (var t = new DisposableTexture(LoadRawPng($"{PartsFolder}/Katana_Drawn.png")))
            {
                Color32[] px = t.tex.GetPixels32();
                int w = t.tex.width, h = t.tex.height;
                int minX = w;
                for (int x = 0; x < w; x++)
                {
                    for (int y = 0; y < h; y++)
                    {
                        if (px[y * w + x].a > 0) { minX = Mathf.Min(minX, x); break; }
                    }
                    if (minX < w) break;
                }
                int tsubaX = minX + 5;
                for (int x = minX; x < w; x++)
                {
                    int colMinY = h, colMaxY = -1;
                    for (int y = 0; y < h; y++)
                    {
                        if (px[y * w + x].a > 0)
                        {
                            if (y < colMinY) colMinY = y;
                            if (y > colMaxY) colMaxY = y;
                        }
                    }
                    if (colMaxY - colMinY >= 4) { tsubaX = x; break; }
                }
                float handleGripX = Mathf.Max(minX + 1f, tsubaX - 1.5f);
                Vector2Int handleY = GetOpaqueBoundsY(px, w, h, minX, Mathf.Max(minX, tsubaX - 1));
                float handleCenterY = (handleY.x + handleY.y + 1) * 0.5f;
                pivots.katana = new Vector2(handleGripX / w, handleCenterY / h);
            }

            // Compute anatomical rest angles from straight down (-Y)
            pivots.restRightUpperArm = CalcRestAngleFromDown(pivots.rightUpperArm, pivots.rightForearm);
            pivots.restRightForearm = CalcRestAngleFromDown(pivots.rightForearm, pivots.rightHandGrip);
            pivots.restLeftUpperArm = CalcRestAngleFromDown(pivots.leftUpperArm, pivots.leftForearm);
            pivots.restLeftForearm = CalcRestAngleFromDown(pivots.leftForearm, pivots.leftHandTip);
            pivots.restRightThigh = CalcRestAngleFromDown(pivots.rightThigh, pivots.rightCalf);
            pivots.restRightCalf = CalcRestAngleFromDown(pivots.rightCalf, pivots.rightAnkle);
            pivots.restLeftThigh = CalcRestAngleFromDown(pivots.leftThigh, pivots.leftCalf);
            pivots.restLeftCalf = CalcRestAngleFromDown(pivots.leftCalf, pivots.leftAnkle);

            // Apply custom pivots to all single-part sprites
            ApplyPartSpritePivot($"{PartsFolder}/Torso_Katana.png", pivots.torso);
            ApplyPartSpritePivot($"{PartsFolder}/Torso_EmptyScabbard.png", pivots.torso);
            ApplyPartSpritePivot($"{PartsFolder}/Head.png", pivots.head);

            ApplyPartSpritePivot($"{PartsFolder}/RightArm.png", pivots.rightUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/RightUpperArm.png", pivots.rightUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/RightForearm.png", pivots.rightForearm);

            ApplyPartSpritePivot($"{PartsFolder}/LeftArm_Combat.png", pivots.leftUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/LeftUpperArm_Combat.png", pivots.leftUpperArm);
            ApplyPartSpritePivot($"{PartsFolder}/LeftForearm_Combat.png", pivots.leftForearm);

            ApplyPartSpritePivot($"{PartsFolder}/RightLeg.png", pivots.rightThigh);
            ApplyPartSpritePivot($"{PartsFolder}/RightThigh.png", pivots.rightThigh);
            ApplyPartSpritePivot($"{PartsFolder}/RightCalf.png", pivots.rightCalf);

            ApplyPartSpritePivot($"{PartsFolder}/LeftLeg.png", pivots.leftThigh);
            ApplyPartSpritePivot($"{PartsFolder}/LeftThigh.png", pivots.leftThigh);
            ApplyPartSpritePivot($"{PartsFolder}/LeftCalf.png", pivots.leftCalf);

            ApplyPartSpritePivot($"{PartsFolder}/Katana_Drawn.png", pivots.katana);

            return pivots;
        }

        private static void ApplyPartSpritePivot(string assetPath, Vector2 pivot)
        {
            string actualPath = ResolveAssetPathCaseInsensitive(assetPath);
            var importer = AssetImporter.GetAtPath(actualPath) as TextureImporter;
            if (importer == null)
            {
                throw new InvalidOperationException($"TextureImporter not found for {assetPath}");
            }

            var settings = new TextureImporterSettings();
            importer.ReadTextureSettings(settings);
            settings.spriteMode = (int)SpriteImportMode.Single;
            settings.spriteAlignment = (int)SpriteAlignment.Custom;
            settings.spritePivot = pivot;
            settings.spritePixelsPerUnit = PixelsPerUnit;
            importer.SetTextureSettings(settings);

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.spritePixelsPerUnit = PixelsPerUnit;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.SaveAndReimport();
        }

        private static string ResolveAssetPathCaseInsensitive(string assetPath)
        {
            foreach (string p in AssetDatabase.GetAllAssetPaths())
            {
                if (string.Equals(p, assetPath, StringComparison.OrdinalIgnoreCase))
                    return p;
            }
            return assetPath;
        }

        private static MotionSpec[] BuildMotionSpecs()
        {
            const float px = 1f / PixelsPerUnit;

            return new[]
            {
                // ① CROW_Idle (2 frames, 128x64): Steady crow_clean_64.png pose (0px body bob, subtle visor pulse at 2 FPS)
                new MotionSpec
                {
                    name = "CROW_Idle",
                    isCombat = false,
                    isLoop = true,
                    bakeFromRig = false,
                    fps = 2f,
                    frames = new[]
                    {
                        new PartPose { torsoAngle = 0f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 0f },
                        new PartPose { torsoAngle = 0f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 0f }
                    }
                },

                // ② CROW_Run (8 frames, 512x64):
                // 16 FPS smooth 8-frame Sprint cycle (4 frames/stride, Loop Time = true)
                new MotionSpec
                {
                    name = "CROW_Run",
                    isCombat = false,
                    isLoop = true,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -17f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 13f,
                            rightThighAngle = 38f, rightKneeBend = -12f,
                            leftThighAngle = -36f, leftKneeBend = -45f,
                            rightUpperArmAngle = -46f, rightElbowBend = 32f
                        },
                        new PartPose
                        {
                            torsoAngle = -20f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 16f,
                            rightThighAngle = 12f, rightKneeBend = -28f,
                            leftThighAngle = 5f, leftKneeBend = -85f,
                            rightUpperArmAngle = -30f, rightElbowBend = 46f
                        },
                        new PartPose
                        {
                            torsoAngle = -18f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 14f,
                            rightThighAngle = -18f, rightKneeBend = -18f,
                            leftThighAngle = 48f, leftKneeBend = -80f,
                            rightUpperArmAngle = -12f, rightElbowBend = 60f
                        },
                        new PartPose
                        {
                            torsoAngle = -15f, torsoOffsetX = 0f, torsoOffsetY = 1f * px, headAngle = 11f,
                            rightThighAngle = -42f, rightKneeBend = -32f,
                            leftThighAngle = 42f, leftKneeBend = -38f,
                            rightUpperArmAngle = 4f, rightElbowBend = 70f
                        },
                        new PartPose
                        {
                            torsoAngle = -17f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 13f,
                            rightThighAngle = -36f, rightKneeBend = -45f,
                            leftThighAngle = 38f, leftKneeBend = -12f,
                            rightUpperArmAngle = -8f, rightElbowBend = 62f
                        },
                        new PartPose
                        {
                            torsoAngle = -20f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 16f,
                            rightThighAngle = 5f, rightKneeBend = -85f,
                            leftThighAngle = 12f, leftKneeBend = -28f,
                            rightUpperArmAngle = -24f, rightElbowBend = 48f
                        },
                        new PartPose
                        {
                            torsoAngle = -18f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 14f,
                            rightThighAngle = 48f, rightKneeBend = -80f,
                            leftThighAngle = -18f, leftKneeBend = -18f,
                            rightUpperArmAngle = -38f, rightElbowBend = 38f
                        },
                        new PartPose
                        {
                            torsoAngle = -15f, torsoOffsetX = 0f, torsoOffsetY = 1f * px, headAngle = 11f,
                            rightThighAngle = 42f, rightKneeBend = -38f,
                            leftThighAngle = -42f, leftKneeBend = -32f,
                            rightUpperArmAngle = -48f, rightElbowBend = 30f
                        }
                    }
                },

                // ②-B CROW_Run_Combat (6 frames, 384x64):
                // Katana ZERO STANDARD GRIP sprint pose: RightUpperArm -16°~-22°, RightForearm +62°~+68° at waist/abdomen,
                // protruding 5px Tsuka + cyan Kashira pommel, blade LOCKED to +20° (160f) across all 6 frames
                new MotionSpec
                {
                    name = "CROW_Run_Combat",
                    isCombat = true,
                    isLoop = true,
                    bakeFromRig = false,
                    fps = 12f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 12f,
                            rightThighAngle = 35f, rightKneeBend = -15f,
                            leftThighAngle = -30f, leftKneeBend = -20f,
                            rightUpperArmAngle = -19f, rightElbowBend = 65f,
                            leftUpperArmAngle = 2f, leftElbowBend = 48f,
                            katanaWorldAngle = 160f
                        },
                        new PartPose
                        {
                            torsoAngle = -19f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 14f,
                            rightThighAngle = -5f, rightKneeBend = -10f,
                            leftThighAngle = 45f, leftKneeBend = -75f,
                            rightUpperArmAngle = -16f, rightElbowBend = 68f,
                            leftUpperArmAngle = -14f, leftElbowBend = 40f,
                            katanaWorldAngle = 160f
                        },
                        new PartPose
                        {
                            torsoAngle = -13f, torsoOffsetX = 0f, torsoOffsetY = 2f * px, headAngle = 10f,
                            rightThighAngle = -40f, rightKneeBend = -15f,
                            leftThighAngle = 40f, leftKneeBend = -35f,
                            rightUpperArmAngle = -22f, rightElbowBend = 62f,
                            leftUpperArmAngle = -64f, leftElbowBend = 14f,
                            katanaWorldAngle = 160f
                        },
                        new PartPose
                        {
                            torsoAngle = -16f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 12f,
                            rightThighAngle = -30f, rightKneeBend = -20f,
                            leftThighAngle = 35f, leftKneeBend = -15f,
                            rightUpperArmAngle = -19f, rightElbowBend = 65f,
                            leftUpperArmAngle = -60f, leftElbowBend = 18f,
                            katanaWorldAngle = 160f
                        },
                        new PartPose
                        {
                            torsoAngle = -19f, torsoOffsetX = 0f, torsoOffsetY = -2f * px, headAngle = 14f,
                            rightThighAngle = 45f, rightKneeBend = -75f,
                            leftThighAngle = -5f, leftKneeBend = -10f,
                            rightUpperArmAngle = -16f, rightElbowBend = 68f,
                            leftUpperArmAngle = -10f, leftElbowBend = 44f,
                            katanaWorldAngle = 160f
                        },
                        new PartPose
                        {
                            torsoAngle = -13f, torsoOffsetX = 0f, torsoOffsetY = 2f * px, headAngle = 10f,
                            rightThighAngle = 40f, rightKneeBend = -35f,
                            leftThighAngle = -40f, leftKneeBend = -15f,
                            rightUpperArmAngle = -22f, rightElbowBend = 62f,
                            leftUpperArmAngle = 4f, leftElbowBend = 50f,
                            katanaWorldAngle = 160f
                        }
                    }
                },

                // ③ CROW_Jump (3 frames, 192x64 - 14 FPS, Loop = false): J1 Launch (+2px), J2 Ascent (+5px), J3 Apex (+6px)
                new MotionSpec
                {
                    name = "CROW_Jump",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 14f,
                    frames = new[]
                    {
                        // J1 (Launch, +2px): Torso +14°, Head -10°, Arm -38°/+28°, R-Leg +34°/-60°, L-Leg -26°/-14°
                        new PartPose
                        {
                            torsoAngle = -14f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 10f,
                            rightThighAngle = 34f, rightKneeBend = -60f,
                            leftThighAngle = -26f, leftKneeBend = -14f,
                            rightUpperArmAngle = -38f, rightElbowBend = 28f,
                            overrideGroundClearance = true, groundClearancePx = 2
                        },
                        // J2 (Ascent, +5px): Torso +10°, Head -8°, Arm -24°/+45°, R-Leg +54°/-90°, L-Leg -18°/-52°
                        new PartPose
                        {
                            torsoAngle = -10f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 8f,
                            rightThighAngle = 54f, rightKneeBend = -90f,
                            leftThighAngle = -18f, leftKneeBend = -52f,
                            rightUpperArmAngle = -24f, rightElbowBend = 45f,
                            overrideGroundClearance = true, groundClearancePx = 5
                        },
                        // J3 (Apex, +6px): Torso +6°, Head -4°, Arm -14°/+38°, R-Leg +38°/-68°, L-Leg -22°/-58°
                        new PartPose
                        {
                            torsoAngle = -6f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 4f,
                            rightThighAngle = 38f, rightKneeBend = -68f,
                            leftThighAngle = -22f, leftKneeBend = -58f,
                            rightUpperArmAngle = -14f, rightElbowBend = 38f,
                            overrideGroundClearance = true, groundClearancePx = 6
                        }
                    }
                },

                // ④ CROW_Fall (3 frames, 192x64 - 12 FPS, Loop = true): F1 Drop Start (+4px), F2 Descending (+3px), F3 Descent Loop (+4px)
                new MotionSpec
                {
                    name = "CROW_Fall",
                    isCombat = false,
                    isLoop = true,
                    bakeFromRig = true,
                    fps = 12f,
                    frames = new[]
                    {
                        // F1 (Drop Start, +4px): Torso +5°, Head -3°, Arm -16°/+32°, R-Leg +24°/-34°, L-Leg -20°/-54°
                        new PartPose
                        {
                            torsoAngle = -5f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 3f,
                            rightThighAngle = 24f, rightKneeBend = -34f,
                            leftThighAngle = -20f, leftKneeBend = -54f,
                            rightUpperArmAngle = -16f, rightElbowBend = 32f,
                            overrideGroundClearance = true, groundClearancePx = 4
                        },
                        // F2 (Descending, +3px): Torso +7°, Head -5°, Arm -22°/+26°, R-Leg +20°/-28°, L-Leg -24°/-60°
                        new PartPose
                        {
                            torsoAngle = -7f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 5f,
                            rightThighAngle = 20f, rightKneeBend = -28f,
                            leftThighAngle = -24f, leftKneeBend = -60f,
                            rightUpperArmAngle = -22f, rightElbowBend = 26f,
                            overrideGroundClearance = true, groundClearancePx = 3
                        },
                        // F3 (Descent Loop, +4px): Torso +6°, Head -4°, Arm -18°/+30°, R-Leg +22°/-32°, L-Leg -22°/-56°
                        new PartPose
                        {
                            torsoAngle = -6f, torsoOffsetX = 0f, torsoOffsetY = 0f, headAngle = 4f,
                            rightThighAngle = 22f, rightKneeBend = -32f,
                            leftThighAngle = -22f, leftKneeBend = -56f,
                            rightUpperArmAngle = -18f, rightElbowBend = 30f,
                            overrideGroundClearance = true, groundClearancePx = 4
                        }
                    }
                },

                // ④-B CROW_Air (1 frame, 64x64 - Generated via Tools/generate_crow_air.py, long straight leg + pointed toe):
                new MotionSpec
                {
                    name = "CROW_Air",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 12f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -3f, torsoOffsetX = 0f, torsoOffsetY = -1f * px, headAngle = 2f,
                            rightThighAngle = 58f, rightKneeBend = -82f,
                            leftThighAngle = -4f, leftKneeBend = 2f,
                            rightUpperArmAngle = -38f, rightElbowBend = 12f
                        }
                    }
                },

                // ⑤ CROW_Roll (4 frames, 256x64): Generated via Python pixel silhouette synthesis (Tools/generate_roll_and_katana_v3.py)
                new MotionSpec
                {
                    name = "CROW_Roll",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 14f,
                    frames = new PartPose[4]
                },

                // ⑥ CROW_Slash_1 / CROW_Slash_Up / CROW_Slash_Down / CROW_Slash_VFX (Generated via Tools/generate_all_slashes_and_vfx.py):
                new MotionSpec
                {
                    name = "CROW_Slash_1",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_Slash_Up",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_Slash_Down",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_Slash_VFX",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 28f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_DashSlash",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[4]
                },
                new MotionSpec
                {
                    name = "CROW_Death",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 14f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_Slide",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_WallSlide",
                    isCombat = false,
                    isLoop = true,
                    bakeFromRig = false,
                    fps = 12f,
                    frames = new PartPose[3]
                },
                new MotionSpec
                {
                    name = "CROW_WallJump",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[4]
                },
                new MotionSpec
                {
                    name = "CROW_Crouch",
                    isCombat = false,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 12f,
                    frames = new PartPose[2]
                },

                new MotionSpec
                {
                    name = "CROW_Slash_2",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_Slash_3",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },
                new MotionSpec
                {
                    name = "CROW_Slash_4",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = false,
                    fps = 16f,
                    frames = new PartPose[5]
                },

                // ⑧ CROW_Dash_Slash (3 frames, 192x64 - Katana ZERO Piercing Iaido Blitz):
                // F0: Ultra-low near-horizontal body blitzing forward + full-width cyan laser slash trail
                // F1: Post-pierce low crouched lunge with katana extended long behind back
                // F2: Low knee-bent combat stance recovery
                new MotionSpec
                {
                    name = "CROW_Dash_Slash",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 16f,
                    frames = new[]
                    {
                        // F0: Ultra-low horizontal blitz + full-screen cyan laser slash line
                        new PartPose
                        {
                            torsoAngle = -38f, torsoOffsetX = -2f * px, torsoOffsetY = -4f * px, headAngle = 30f,
                            rightThighAngle = -54f, rightKneeBend = 0f,
                            leftThighAngle = 80f, leftKneeBend = -92f,
                            rightUpperArmAngle = 90f, rightElbowBend = 0f,
                            leftUpperArmAngle = -52f, leftElbowBend = 20f,
                            katanaWorldAngle = 0f
                        },
                        // F1: Post-pierce low lunge with straight arm & katana extended behind back
                        new PartPose
                        {
                            torsoAngle = -34f, torsoOffsetX = 6f * px, torsoOffsetY = -4f * px, headAngle = 26f,
                            rightThighAngle = -50f, rightKneeBend = 0f,
                            leftThighAngle = 72f, leftKneeBend = -86f,
                            rightUpperArmAngle = -82f, rightElbowBend = 0f,
                            leftUpperArmAngle = 52f, leftElbowBend = 30f,
                            katanaWorldAngle = 175f
                        },
                        // F2: Low knee-bent combat recovery stance
                        new PartPose
                        {
                            torsoAngle = -24f, torsoOffsetX = -4f * px, torsoOffsetY = -4f * px, headAngle = 18f,
                            rightThighAngle = -42f, rightKneeBend = -16f,
                            leftThighAngle = 62f, leftKneeBend = -74f,
                            rightUpperArmAngle = 74f, rightElbowBend = 14f,
                            leftUpperArmAngle = -20f, leftElbowBend = 35f,
                            katanaWorldAngle = -12f
                        }
                    }
                },

                // ⑨ CROW_Parry (2 frames, 128x64 - Katana ZERO Deflect + Blade Spark):
                // F0: Deep knee-bent horse stance thrusting katana diagonally forward-up + bright white/cyan starburst spark at blade center
                // F1: Deflect knockback recoil pushing torso slightly back
                new MotionSpec
                {
                    name = "CROW_Parry",
                    isCombat = true,
                    isLoop = false,
                    bakeFromRig = true,
                    fps = 10f,
                    frames = new[]
                    {
                        new PartPose
                        {
                            torsoAngle = -14f, torsoOffsetX = -3f * px, torsoOffsetY = -4f * px, headAngle = 10f,
                            rightThighAngle = 60f, rightKneeBend = -74f,
                            leftThighAngle = -36f, leftKneeBend = -38f,
                            rightUpperArmAngle = 92f, rightElbowBend = 10f,
                            leftUpperArmAngle = 82f, leftElbowBend = 16f,
                            katanaWorldAngle = 54f
                        },
                        new PartPose
                        {
                            torsoAngle = -6f, torsoOffsetX = -6f * px, torsoOffsetY = -5f * px, headAngle = 4f,
                            rightThighAngle = 66f, rightKneeBend = -82f,
                            leftThighAngle = -42f, leftKneeBend = -48f,
                            rightUpperArmAngle = 84f, rightElbowBend = 16f,
                            leftUpperArmAngle = 74f, leftElbowBend = 22f,
                            katanaWorldAngle = 60f
                        }
                    }
                }
            };
        }

        private static Sprite LoadPartSprite(string fileName)
        {
            string p = ResolveAssetPathCaseInsensitive($"{PartsFolder}/{fileName}");
            var sp = AssetDatabase.LoadAssetAtPath<Sprite>(p);
            if (sp == null)
                throw new InvalidOperationException($"Failed to load Sprite at {p}");
            return sp;
        }

        private static void SetPixelSafe(Color32[] pixels, int x, int y, Color32 c)
        {
            if (x >= 0 && x < FrameSize && y >= 0 && y < FrameSize)
            {
                pixels[y * FrameSize + x] = c;
            }
        }

        private static void ApplyKatanaZeroSmearOrSpark(string motionName, int frameIdx, Color32[] framePixels, float gripX, float gripY, float katanaWorldAngle)
        {
            var whiteCore = new Color32(235, 252, 255, 255);
            var cyanBright = new Color32(40, 244, 255, 255);
            var cyanMid = new Color32(53, 236, 250, 255);
            var cyanDeep = new Color32(36, 91, 130, 255);

            float rad = katanaWorldAngle * Mathf.Deg2Rad;
            float tipX = gripX + 16.5f * Mathf.Cos(rad);
            float tipY = gripY + 16.5f * Mathf.Sin(rad);
            float midX = gripX + 9.0f * Mathf.Cos(rad);
            float midY = gripY + 9.0f * Mathf.Sin(rad);

            if (motionName == "CROW_Slash_1")
            {
                if (frameIdx == 0)
                {
                    // Sharp white-core + cyan-edge fan/crescent slash smear centered so its outer rim passes right through (tipX, tipY)
                    float rOuter = 18.0f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.5f));
                    int arcCy = Mathf.RoundToInt(tipY);
                    for (int dy = -13; dy <= 13; dy++)
                    {
                        for (int dx = 4; dx <= 20; dx++)
                        {
                            int px = arcCx + dx;
                            int py = arcCy + dy;
                            if (px < 1 || px > 62 || py < 1 || py > 62) continue;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                            if (ang >= -36f && ang <= 36f)
                            {
                                float normAng = Mathf.Abs(ang) / 36f;
                                float thickness = Mathf.Lerp(6.4f, 1.3f, normAng);
                                if (r <= rOuter && r >= rOuter - thickness)
                                {
                                    float edgeDist = rOuter - r;
                                    if (edgeDist <= 1.4f && normAng < 0.72f)
                                        SetPixelSafe(framePixels, px, py, whiteCore);
                                    else if (edgeDist <= 2.9f)
                                        SetPixelSafe(framePixels, px, py, cyanBright);
                                    else if (edgeDist <= 4.5f)
                                        SetPixelSafe(framePixels, px, py, cyanMid);
                                    else
                                        SetPixelSafe(framePixels, px, py, cyanDeep);
                                }
                            }
                        }
                    }
                }
                else if (frameIdx == 1)
                {
                    float rOuter = 17.5f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.0f));
                    int arcCy = Mathf.RoundToInt(tipY + 1f);
                    for (int deg = -28; deg <= 28; deg += 2)
                    {
                        float a = deg * Mathf.Deg2Rad;
                        int px = Mathf.Clamp(Mathf.RoundToInt(arcCx + rOuter * Mathf.Cos(a)), 1, 62);
                        int py = Mathf.Clamp(Mathf.RoundToInt(arcCy + rOuter * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px, py, Mathf.Abs(deg) < 12 ? cyanBright : cyanMid);
                        int px2 = Mathf.Clamp(Mathf.RoundToInt(arcCx + (rOuter - 1f) * Mathf.Cos(a)), 1, 62);
                        int py2 = Mathf.Clamp(Mathf.RoundToInt(arcCy + (rOuter - 1f) * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px2, py2, cyanDeep);
                    }
                }
            }
            else if (motionName == "CROW_Slash_2")
            {
                if (frameIdx == 0)
                {
                    // Upward-sweeping cyan crescent smear centered around the shoulder/hand so the crescent wraps right into (tipX, tipY)
                    float rOuter = 19.5f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.5f) * Mathf.Cos(rad));
                    int arcCy = Mathf.RoundToInt(tipY - (rOuter - 1.5f) * Mathf.Sin(rad));
                    for (int dy = -12; dy <= 22; dy++)
                    {
                        for (int dx = 2; dx <= 22; dx++)
                        {
                            int px = arcCx + dx;
                            int py = arcCy + dy;
                            if (px < 1 || px > 62 || py < 1 || py > 62) continue;
                            float r = Mathf.Sqrt(dx * dx + dy * dy);
                            float ang = Mathf.Atan2(dy, dx) * Mathf.Rad2Deg;
                            if (ang >= -20f && ang <= 58f)
                            {
                                float normAng = Mathf.Abs(ang - 24f) / 42f;
                                float thickness = Mathf.Lerp(5.8f, 1.3f, Mathf.Clamp01(normAng));
                                if (r <= rOuter && r >= rOuter - thickness)
                                {
                                    float edgeDist = rOuter - r;
                                    if (edgeDist <= 1.4f && normAng < 0.72f)
                                        SetPixelSafe(framePixels, px, py, whiteCore);
                                    else if (edgeDist <= 2.8f)
                                        SetPixelSafe(framePixels, px, py, cyanBright);
                                    else if (edgeDist <= 4.3f)
                                        SetPixelSafe(framePixels, px, py, cyanMid);
                                    else
                                        SetPixelSafe(framePixels, px, py, cyanDeep);
                                }
                            }
                        }
                    }
                }
                else if (frameIdx == 1)
                {
                    float rOuter = 19.5f;
                    int arcCx = Mathf.RoundToInt(tipX - (rOuter - 1.5f) * Mathf.Cos(rad));
                    int arcCy = Mathf.RoundToInt(tipY - (rOuter - 1.5f) * Mathf.Sin(rad));
                    for (int deg = 4; deg <= 56; deg += 3)
                    {
                        float a = deg * Mathf.Deg2Rad;
                        int px = Mathf.Clamp(Mathf.RoundToInt(arcCx + rOuter * Mathf.Cos(a)), 1, 62);
                        int py = Mathf.Clamp(Mathf.RoundToInt(arcCy + rOuter * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px, py, deg > 24 ? cyanBright : cyanMid);
                        int px2 = Mathf.Clamp(Mathf.RoundToInt(arcCx + (rOuter - 1f) * Mathf.Cos(a)), 1, 62);
                        int py2 = Mathf.Clamp(Mathf.RoundToInt(arcCy + (rOuter - 1f) * Mathf.Sin(a)), 1, 62);
                        SetPixelSafe(framePixels, px2, py2, cyanDeep);
                    }
                }
            }
            else if (motionName == "CROW_Dash_Slash")
            {
                int laserY = Mathf.Clamp(Mathf.RoundToInt(gripY), 6, 58);
                if (frameIdx == 0)
                {
                    // Full-width horizontal cyan + white-core laser slash trail aligned with the katana blade
                    for (int x = 2; x <= 61; x++)
                    {
                        SetPixelSafe(framePixels, x, laserY, whiteCore);
                        if (x >= 6 && x <= 60)
                        {
                            SetPixelSafe(framePixels, x, laserY + 1, cyanBright);
                            SetPixelSafe(framePixels, x, laserY - 1, cyanBright);
                        }
                        if (x >= 14 && x <= 57 && x % 2 == 0)
                        {
                            SetPixelSafe(framePixels, x, laserY + 2, cyanDeep);
                            SetPixelSafe(framePixels, x, laserY - 2, cyanDeep);
                        }
                    }
                    int flareX = Mathf.Clamp(Mathf.RoundToInt(tipX), 48, 59);
                    for (int dy = -4; dy <= 4; dy++)
                    {
                        SetPixelSafe(framePixels, flareX, laserY + dy, Mathf.Abs(dy) <= 1 ? whiteCore : cyanBright);
                    }
                }
                else if (frameIdx == 1)
                {
                    for (int x = 3; x <= 59; x++)
                    {
                        if (x % 3 != 0)
                            SetPixelSafe(framePixels, x, laserY, x > 30 ? cyanBright : cyanMid);
                        if (x % 4 == 0)
                            SetPixelSafe(framePixels, x, laserY + 1, cyanDeep);
                    }
                }
            }
            else if (motionName == "CROW_Parry")
            {
                int sx = Mathf.Clamp(Mathf.RoundToInt(midX), 8, 55);
                int sy = Mathf.Clamp(Mathf.RoundToInt(midY), 8, 55);
                if (frameIdx == 0)
                {
                    // Bright white-core & cyan starburst spark centered directly on the raised diagonal katana blade
                    for (int r = -6; r <= 6; r++)
                    {
                        SetPixelSafe(framePixels, sx + r, sy, Mathf.Abs(r) <= 2 ? whiteCore : cyanBright);
                        SetPixelSafe(framePixels, sx, sy + r, Mathf.Abs(r) <= 2 ? whiteCore : cyanBright);
                    }
                    for (int r = -4; r <= 4; r++)
                    {
                        SetPixelSafe(framePixels, sx + r, sy + r, Mathf.Abs(r) <= 2 ? whiteCore : cyanMid);
                        SetPixelSafe(framePixels, sx + r, sy - r, Mathf.Abs(r) <= 2 ? whiteCore : cyanMid);
                    }
                    for (int dy = -2; dy <= 2; dy++)
                    {
                        for (int dx = -2; dx <= 2; dx++)
                        {
                            if (Mathf.Abs(dx) <= 1 && Mathf.Abs(dy) <= 1)
                                SetPixelSafe(framePixels, sx + dx, sy + dy, whiteCore);
                            else if (Mathf.Abs(dx) + Mathf.Abs(dy) <= 3)
                                SetPixelSafe(framePixels, sx + dx, sy + dy, cyanBright);
                        }
                    }
                }
                else if (frameIdx == 1)
                {
                    int[,] pts = { { -4, 3 }, { 4, 4 }, { 5, -2 }, { -3, -4 }, { 0, 5 }, { 3, 0 } };
                    for (int i = 0; i < pts.GetLength(0); i++)
                    {
                        SetPixelSafe(framePixels, sx + pts[i, 0], sy + pts[i, 1], i < 3 ? cyanBright : cyanMid);
                    }
                }
            }
        }

        private static void BakeAllSheets(MotionSpec[] motions, PartPivots pivots)
        {
            Shader unlitShader = Shader.Find("Universal Render Pipeline/2D/Sprite-Unlit-Default");
            if (unlitShader == null) unlitShader = Shader.Find("Sprites/Default");
            var spriteMat = new Material(unlitShader);

            Scene previewScene = EditorSceneManager.NewPreviewScene();
            var rt = new RenderTexture(FrameSize, FrameSize, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                filterMode = FilterMode.Point,
                antiAliasing = 1,
                useMipMap = false,
                autoGenerateMips = false
            };
            rt.Create();

            Camera cam = null;
            try
            {
                var camGo = new GameObject("BakeCamera");
                SceneManager.MoveGameObjectToScene(camGo, previewScene);
                cam = camGo.AddComponent<Camera>();
                cam.scene = previewScene;
                cam.orthographic = true;
                cam.orthographicSize = 0.5f;
                cam.aspect = 1.0f;
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
                cam.nearClipPlane = -10f;
                cam.farClipPlane = 10f;
                cam.allowMSAA = false;
                cam.allowHDR = false;
                cam.targetTexture = rt;
                camGo.transform.position = new Vector3(0.5f - pivots.torso.x, 0.5f - pivots.torso.y, -5f);

                var urpData = camGo.GetComponent<UniversalAdditionalCameraData>();
                if (urpData == null) urpData = camGo.AddComponent<UniversalAdditionalCameraData>();
                urpData.renderPostProcessing = false;
                urpData.antialiasing = AntialiasingMode.None;
                urpData.renderShadows = false;
                urpData.requiresColorOption = CameraOverrideOption.Off;
                urpData.requiresDepthOption = CameraOverrideOption.Off;

                var rigRoot = new GameObject("CROW_Rig");
                SceneManager.MoveGameObjectToScene(rigRoot, previewScene);
                rigRoot.transform.position = Vector3.zero;

                SpriteRenderer CreatePartNode(string nodeName, string spriteFile, Transform parent, Vector3 localPos, int sortingOrder)
                {
                    var go = new GameObject(nodeName);
                    if (parent != null)
                        go.transform.SetParent(parent, false);
                    else
                        SceneManager.MoveGameObjectToScene(go, previewScene);
                    go.transform.localPosition = localPos;
                    var sr = go.AddComponent<SpriteRenderer>();
                    sr.sprite = LoadPartSprite(spriteFile);
                    sr.sharedMaterial = spriteMat;
                    sr.sortingOrder = sortingOrder;
                    return sr;
                }

                var torsoPivotGo = new GameObject("Torso");
                torsoPivotGo.transform.SetParent(rigRoot.transform, false);
                torsoPivotGo.transform.localPosition = Vector3.zero;

                var torsoKatanaSR = CreatePartNode("Torso_Katana", "Torso_Katana.png", torsoPivotGo.transform, Vector3.zero, 2);
                var torsoEmptySR = CreatePartNode("Torso_EmptyScabbard", "Torso_EmptyScabbard.png", torsoPivotGo.transform, Vector3.zero, 2);

                var headSR = CreatePartNode("Head", "Head.png", torsoPivotGo.transform,
                    new Vector3(pivots.head.x - pivots.torso.x, pivots.head.y - pivots.torso.y, 0f), 3);

                // Right 2-stage arm: Torso -> RightUpperArm -> RightForearm -> Katana_Drawn
                var rightUpperArmSR = CreatePartNode("RightUpperArm", "RightUpperArm.png", torsoPivotGo.transform,
                    new Vector3(pivots.rightUpperArm.x - pivots.torso.x, pivots.rightUpperArm.y - pivots.torso.y, 0f), 5);

                var rightForearmSR = CreatePartNode("RightForearm", "RightForearm.png", rightUpperArmSR.transform,
                    new Vector3(pivots.rightForearm.x - pivots.rightUpperArm.x, pivots.rightForearm.y - pivots.rightUpperArm.y, 0f), 5);

                var katanaSR = CreatePartNode("Katana_Drawn", "Katana_Drawn.png", rightForearmSR.transform,
                    new Vector3(pivots.rightHandGrip.x - pivots.rightForearm.x, pivots.rightHandGrip.y - pivots.rightForearm.y, 0f), 6);

                // Left 2-stage combat arm: Torso -> LeftUpperArm_Combat -> LeftForearm_Combat
                var leftUpperArmSR = CreatePartNode("LeftUpperArm_Combat", "LeftUpperArm_Combat.png", torsoPivotGo.transform,
                    new Vector3(pivots.leftUpperArm.x - pivots.torso.x, pivots.leftUpperArm.y - pivots.torso.y, 0f), 0);

                var leftForearmSR = CreatePartNode("LeftForearm_Combat", "LeftForearm_Combat.png", leftUpperArmSR.transform,
                    new Vector3(pivots.leftForearm.x - pivots.leftUpperArm.x, pivots.leftForearm.y - pivots.leftUpperArm.y, 0f), 0);

                // Right 2-stage leg: Torso -> RightThigh -> RightCalf
                var rightThighSR = CreatePartNode("RightThigh", "RightThigh.png", torsoPivotGo.transform,
                    new Vector3(pivots.rightThigh.x - pivots.torso.x, pivots.rightThigh.y - pivots.torso.y, 0f), 4);

                var rightCalfSR = CreatePartNode("RightCalf", "RightCalf.png", rightThighSR.transform,
                    new Vector3(pivots.rightCalf.x - pivots.rightThigh.x, pivots.rightCalf.y - pivots.rightThigh.y, 0f), 4);

                // Left 2-stage leg: Torso -> LeftThigh -> LeftCalf
                var leftThighSR = CreatePartNode("LeftThigh", "LeftThigh.png", torsoPivotGo.transform,
                    new Vector3(pivots.leftThigh.x - pivots.torso.x, pivots.leftThigh.y - pivots.torso.y, 0f), 1);

                var leftCalfSR = CreatePartNode("LeftCalf", "LeftCalf.png", leftThighSR.transform,
                    new Vector3(pivots.leftCalf.x - pivots.leftThigh.x, pivots.leftCalf.y - pivots.leftThigh.y, 0f), 1);

                var frameTex = new Texture2D(FrameSize, FrameSize, TextureFormat.RGBA32, false);
                try
                {
                    foreach (MotionSpec motion in motions)
                    {
                        if (!motion.bakeFromRig)
                            continue;

                        int count = motion.frames.Length;
                        var sheetTex = new Texture2D(count * FrameSize, FrameSize, TextureFormat.RGBA32, false);
                        Color32[] sheetPixels = new Color32[count * FrameSize * FrameSize];

                        torsoKatanaSR.gameObject.SetActive(!motion.isCombat);
                        torsoEmptySR.gameObject.SetActive(motion.isCombat);
                        leftUpperArmSR.gameObject.SetActive(motion.isCombat);
                        katanaSR.gameObject.SetActive(motion.isCombat);

                        // For CROW_Run, align both hip sockets at the central pelvis axis so F1-F3 and F4-F6 are 100% symmetric
                        if (motion.name == "CROW_Run")
                        {
                            float hipY = (pivots.rightThigh.y + pivots.leftThigh.y) * 0.5f - pivots.torso.y + (1.5f / PixelsPerUnit);
                            rightThighSR.transform.localPosition = new Vector3(0f, hipY, 0f);
                            leftThighSR.transform.localPosition = new Vector3(0f, hipY, 0f);
                        }
                        else
                        {
                            rightThighSR.transform.localPosition = new Vector3(pivots.rightThigh.x - pivots.torso.x, pivots.rightThigh.y - pivots.torso.y, 0f);
                            leftThighSR.transform.localPosition = new Vector3(pivots.leftThigh.x - pivots.torso.x, pivots.leftThigh.y - pivots.torso.y, 0f);
                        }

                        for (int f = 0; f < count; f++)
                        {
                            PartPose p = motion.frames[f];
                            torsoPivotGo.transform.localPosition = new Vector3(p.torsoOffsetX, p.torsoOffsetY, 0f);
                            torsoPivotGo.transform.localRotation = Quaternion.Euler(0f, 0f, p.torsoAngle);

                            // For CROW_Run, apply symmetric pelvic axial rotation so the forward-driving knee projects cleanly ahead of the standing leg
                            if (motion.name == "CROW_Run")
                            {
                                float baseHipY = (pivots.rightThigh.y + pivots.leftThigh.y) * 0.5f - pivots.torso.y + (2.5f / PixelsPerUnit);
                                float rHipDx = Mathf.Clamp(p.rightThighAngle / 18f, -1.5f, 2.5f) / PixelsPerUnit;
                                float lHipDx = Mathf.Clamp(p.leftThighAngle / 18f, -1.5f, 2.5f) / PixelsPerUnit;
                                float rHipDy = (p.rightThighAngle > 38f ? 1.5f : 0f) / PixelsPerUnit;
                                float lHipDy = (p.leftThighAngle > 38f ? 1.5f : 0f) / PixelsPerUnit;
                                rightThighSR.transform.localPosition = new Vector3(rHipDx, baseHipY + rHipDy, 0f);
                                leftThighSR.transform.localPosition = new Vector3(lHipDx, baseHipY + lHipDy, 0f);
                            }
                            else if (motion.name == "CROW_Air")
                            {
                                // Keep natural hip socket height (+0.5px) so thigh length stays full-proportioned under the suit jacket,
                                // with clean horizontal separation between tucked front leg (+1.5px) and vertical back leg (-1.5px).
                                float baseHipY = (pivots.rightThigh.y + pivots.leftThigh.y) * 0.5f - pivots.torso.y + (0.5f / PixelsPerUnit);
                                float rHipDx = 1.5f / PixelsPerUnit;
                                float lHipDx = -1.5f / PixelsPerUnit;
                                rightThighSR.transform.localPosition = new Vector3(rHipDx, baseHipY, 0f);
                                leftThighSR.transform.localPosition = new Vector3(lHipDx, baseHipY, 0f);
                            }

                            headSR.transform.localRotation = Quaternion.Euler(0f, 0f, p.headAngle);

                            // Calibrated anatomical 2-stage arms (0 deg bend = 100% straight collinear arm!)
                            rightUpperArmSR.transform.rotation = Quaternion.Euler(0f, 0f, p.rightUpperArmAngle - pivots.restRightUpperArm);
                            rightForearmSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.rightUpperArmAngle + p.rightElbowBend) - pivots.restRightForearm);

                            leftUpperArmSR.transform.rotation = Quaternion.Euler(0f, 0f, p.leftUpperArmAngle - pivots.restLeftUpperArm);
                            leftForearmSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.leftUpperArmAngle + p.leftElbowBend) - pivots.restLeftForearm);

                            // Katana blade orientation in world space locked to right hand tip
                            katanaSR.transform.rotation = Quaternion.Euler(0f, 0f, p.katanaWorldAngle);

                            // Calibrated anatomical 2-stage legs (0 deg bend = 100% straight collinear leg!)
                            rightThighSR.transform.rotation = Quaternion.Euler(0f, 0f, p.rightThighAngle - pivots.restRightThigh);
                            rightCalfSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.rightThighAngle + p.rightKneeBend) - pivots.restRightCalf);

                            leftThighSR.transform.rotation = Quaternion.Euler(0f, 0f, p.leftThighAngle - pivots.restLeftThigh);
                            leftCalfSR.transform.rotation = Quaternion.Euler(0f, 0f, (p.leftThighAngle + p.leftKneeBend) - pivots.restLeftCalf);

                            RenderTexture prev = RenderTexture.active;
                            RenderTexture.active = rt;
                            GL.Clear(true, true, new Color(0f, 0f, 0f, 0f));
                            cam.Render();
                            frameTex.ReadPixels(new Rect(0, 0, FrameSize, FrameSize), 0, 0, false);
                            frameTex.Apply(false);
                            RenderTexture.active = prev;

                            Color32[] framePixels = frameTex.GetPixels32();

                            // Enforce exact bottom-up clearance relative to ground row y_top=62 (y_unity=1) if requested
                            if (p.overrideGroundClearance)
                            {
                                int curMinY = FrameSize;
                                for (int y = 0; y < FrameSize; y++)
                                {
                                    bool anyOpaque = false;
                                    int rowStart = y * FrameSize;
                                    for (int x = 0; x < FrameSize; x++)
                                    {
                                        if (framePixels[rowStart + x].a > 0)
                                        {
                                            anyOpaque = true;
                                            break;
                                        }
                                    }
                                    if (anyOpaque)
                                    {
                                        curMinY = y;
                                        break;
                                    }
                                }

                                if (curMinY < FrameSize)
                                {
                                    int desiredMinY = 1 + p.groundClearancePx; // ground y_top=62 -> y_unity=1
                                    int deltaY = desiredMinY - curMinY;
                                    if (deltaY != 0)
                                    {
                                        var shifted = new Color32[FrameSize * FrameSize];
                                        for (int y = 0; y < FrameSize; y++)
                                        {
                                            int ny = y + deltaY;
                                            if (ny >= 0 && ny < FrameSize)
                                            {
                                                Array.Copy(framePixels, y * FrameSize, shifted, ny * FrameSize, FrameSize);
                                            }
                                        }
                                        framePixels = shifted;
                                    }
                                }
                            }

                            // Overlay Katana ZERO pixel-art smears and sparks for combat sheets
                            if (motion.isCombat)
                            {
                                Vector3 gripVp = cam.WorldToViewportPoint(katanaSR.transform.position);
                                float gripX = gripVp.x * FrameSize;
                                float gripY = gripVp.y * FrameSize;
                                ApplyKatanaZeroSmearOrSpark(motion.name, f, framePixels, gripX, gripY, p.katanaWorldAngle);
                            }

                            for (int y = 0; y < FrameSize; y++)
                            {
                                int dstRowOffset = y * (count * FrameSize) + f * FrameSize;
                                int srcRowOffset = y * FrameSize;
                                Array.Copy(framePixels, srcRowOffset, sheetPixels, dstRowOffset, FrameSize);
                            }
                        }

                        sheetTex.SetPixels32(sheetPixels);
                        sheetTex.Apply(false);
                        byte[] pngBytes = sheetTex.EncodeToPNG();
                        UnityEngine.Object.DestroyImmediate(sheetTex);

                        string outPath = Path.GetFullPath($"{SheetsFolder}/{motion.name}.png");
                        File.WriteAllBytes(outPath, pngBytes);
                    }
                }
                finally
                {
                    UnityEngine.Object.DestroyImmediate(frameTex);
                }
            }
            finally
            {
                if (cam != null)
                {
                    cam.targetTexture = null;
                }
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                UnityEngine.Object.DestroyImmediate(spriteMat);
                EditorSceneManager.ClosePreviewScene(previewScene);
            }
        }

        private static void ConfigureAndSliceAllSheets()
        {
            string[] sheetFiles = Directory.GetFiles(Path.GetFullPath(SheetsFolder), "*.png", SearchOption.TopDirectoryOnly);
            foreach (string fullFile in sheetFiles)
            {
                ConfigureAndSliceSheetFile(fullFile);
            }
        }

        private static void ConfigureAndSliceSheetFile(
            string fullFile,
            float pixelsPerUnit = SheetPixelsPerUnit,
            int frameWidth = FrameSize,
            Vector2? customPivot = null,
            int frameHeight = FrameSize)
        {
            string fileName = Path.GetFileName(fullFile);
            if (fileName.StartsWith("preview_", StringComparison.OrdinalIgnoreCase))
                return;

            string assetPath = ResolveAssetPathCaseInsensitive($"{SheetsFolder}/{fileName}");
            var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer == null) return;

            int texW, texH;
            using (var texTmp = new DisposableTexture(LoadRawPng(assetPath)))
            {
                texW = texTmp.tex.width;
                texH = texTmp.tex.height;
            }

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Multiple;
            importer.spritePixelsPerUnit = pixelsPerUnit;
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
                int frameCount = Mathf.Max(1, texW / frameWidth);
                string baseName = Path.GetFileNameWithoutExtension(fileName);
                var rects = new SpriteRect[frameCount];
                Vector2 slicePivot = customPivot ?? new Vector2(0.5f, 2.0f / FrameSize);
                for (int i = 0; i < frameCount; i++)
                {
                    rects[i] = new SpriteRect
                    {
                        name = $"{baseName}_{i}",
                        spriteID = GUID.Generate(),
                        rect = new Rect(i * frameWidth, 0, frameWidth, Mathf.Min(frameHeight, texH)),
                        alignment = SpriteAlignment.Custom,
                        // Align top edge of outsole row y_img=62 (y_unity=2.0) to pivot so soles sit flush on floor even with 0.02m Physics2D contact offset
                        pivot = slicePivot
                    };
                }
                dataProvider.SetSpriteRects(rects);
                dataProvider.Apply();
                importer.SaveAndReimport();
            }
        }

        private static AnimationClip UpdateSingleAnimationClip(MotionSpec motion)
        {
            string sheetPath = ResolveAssetPathCaseInsensitive($"{SheetsFolder}/{motion.name}.png");
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(sheetPath)
                .OfType<Sprite>()
                .OrderBy(s =>
                {
                    int idx = s.name.LastIndexOf('_');
                    return (idx >= 0 && int.TryParse(s.name.Substring(idx + 1), out int n)) ? n : 0;
                })
                .ToArray();

            if (sprites.Length == 0)
                throw new InvalidOperationException($"No sliced sprites found in {sheetPath}");

            string clipPath = $"{AnimationsFolder}/{motion.name}.anim";
            var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            if (clip == null)
            {
                clip = new AnimationClip();
                AssetDatabase.CreateAsset(clip, clipPath);
            }

            clip.frameRate = motion.fps;
            var binding = EditorCurveBinding.PPtrCurve("", typeof(SpriteRenderer), "m_Sprite");
            float step = 1f / motion.fps;

            var keyframes = new ObjectReferenceKeyframe[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe { time = i * step, value = sprites[i] };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            AnimationClipSettings clipSettings = AnimationUtility.GetAnimationClipSettings(clip);
            clipSettings.loopTime = motion.isLoop;
            AnimationUtility.SetAnimationClipSettings(clip, clipSettings);

            EditorUtility.SetDirty(clip);
            return clip;
        }

        private readonly struct DisposableTexture : IDisposable
        {
            public readonly Texture2D tex;
            public DisposableTexture(Texture2D t) { tex = t; }
            public void Dispose() { if (tex != null) UnityEngine.Object.DestroyImmediate(tex); }
        }

        private static void GenerateAnimationsAndController(MotionSpec[] motions)
        {
            var clips = new Dictionary<string, AnimationClip>();

            foreach (MotionSpec motion in motions)
            {
                clips[motion.name] = UpdateSingleAnimationClip(motion);
            }

            BuildOrUpdateAnimatorController(clips);
        }

        private static void BuildOrUpdateAnimatorController(Dictionary<string, AnimationClip> clips)
        {
            string controllerPath = $"{AnimationsFolder}/CROW_Animator.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            }
            else
            {
                // Preserve existing asset GUID so scene Animator references remain intact
                for (int i = controller.parameters.Length - 1; i >= 0; i--)
                    controller.RemoveParameter(i);

                AnimatorStateMachine existingSm = controller.layers[0].stateMachine;
                foreach (var trans in existingSm.anyStateTransitions.ToArray())
                    existingSm.RemoveAnyStateTransition(trans);
                foreach (var cs in existingSm.states.ToArray())
                    existingSm.RemoveState(cs.state);
            }

            // Clean locomotion + attack state machine: Idle <-> Run <-> Air, plus AnyState -> CROW_Slash_1 on Attack trigger
            controller.AddParameter("Speed", AnimatorControllerParameterType.Float);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsGrounded",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = true
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "MoveInput",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter("Attack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CancelAttack", AnimatorControllerParameterType.Trigger);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "AttackDir",
                type = AnimatorControllerParameterType.Int,
                defaultInt = 0
            });
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsDead",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter("Die", AnimatorControllerParameterType.Trigger);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsDodging",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter("Dodge", AnimatorControllerParameterType.Trigger);
            controller.AddParameter("CancelDodge", AnimatorControllerParameterType.Trigger);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsWallSliding",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });
            controller.AddParameter("WallJump", AnimatorControllerParameterType.Trigger);
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = "IsCrouching",
                type = AnimatorControllerParameterType.Bool,
                defaultBool = false
            });

            foreach (string reqClip in new[] { "CROW_Idle", "CROW_Run", "CROW_Air", "CROW_Land", "CROW_Slash_1", "CROW_Slash_2", "CROW_Slash_3", "CROW_Slash_4", "CROW_Slash_Up", "CROW_Slash_Down", "CROW_DashSlash", "CROW_Death", "CROW_Slide", "CROW_WallSlide", "CROW_WallJump", "CROW_Crouch" })
            {
                if (!clips.ContainsKey(reqClip) || clips[reqClip] == null)
                {
                    var loaded = AssetDatabase.LoadAssetAtPath<AnimationClip>($"{AnimationsFolder}/{reqClip}.anim");
                    if (loaded != null) clips[reqClip] = loaded;
                }
            }

            AnimatorStateMachine sm = controller.layers[0].stateMachine;

            AnimatorState AddState(string stateName, string clipName, Vector3 pos)
            {
                AnimatorState st = sm.AddState(stateName, pos);
                if (clips.TryGetValue(clipName, out AnimationClip clip))
                {
                    st.motion = clip;
                }
                return st;
            }

            var stIdle = AddState("CROW_Idle", "CROW_Idle", new Vector3(260, 0, 0));
            var stRun = AddState("CROW_Run", "CROW_Run", new Vector3(520, 0, 0));
            var stAir = AddState("CROW_Air", "CROW_Air", new Vector3(390, -140, 0));
            var stLand = AddState("CROW_Land", "CROW_Land", new Vector3(260, -140, 0));
            var stSlash1 = AddState("CROW_Slash_1", "CROW_Slash_1", new Vector3(160, 140, 0));
            var stSlash2 = AddState("CROW_Slash_2", "CROW_Slash_2", new Vector3(160, 220, 0));
            var stSlash3 = AddState("CROW_Slash_3", "CROW_Slash_3", new Vector3(390, 220, 0));
            var stSlash4 = AddState("CROW_Slash_4", "CROW_Slash_4", new Vector3(620, 220, 0));
            var stSlashUp = AddState("CROW_Slash_Up", "CROW_Slash_Up", new Vector3(390, 140, 0));
            var stSlashDown = AddState("CROW_Slash_Down", "CROW_Slash_Down", new Vector3(620, 140, 0));
            var stDashSlash = AddState("CROW_DashSlash", "CROW_DashSlash", new Vector3(850, 140, 0));
            var stDeath = AddState("CROW_Death", "CROW_Death", new Vector3(60, -140, 0));
            var stSlide = AddState("CROW_Slide", "CROW_Slide", new Vector3(620, -140, 0));
            var stWallSlide = AddState("CROW_WallSlide", "CROW_WallSlide", new Vector3(620, -240, 0));
            var stWallJump = AddState("CROW_WallJump", "CROW_WallJump", new Vector3(390, -240, 0));
            var stCrouch = AddState("CROW_Crouch", "CROW_Crouch", new Vector3(40, 0, 0));

            sm.defaultState = stIdle;

            AnimatorStateTransition AddImmediateTransition(AnimatorState from, AnimatorState to)
            {
                var t = from.AddTransition(to);
                t.hasExitTime = false;
                t.duration = 0f;
                t.exitTime = 0f;
                return t;
            }

            var tIdleToRun = AddImmediateTransition(stIdle, stRun);
            tIdleToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tIdleToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tRunToIdle = AddImmediateTransition(stRun, stIdle);
            tRunToIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tRunToIdle.AddCondition(AnimatorConditionMode.Less, 0.1f, "Speed");

            var tIdleToAir = AddImmediateTransition(stIdle, stAir);
            tIdleToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            var tRunToAir = AddImmediateTransition(stRun, stAir);
            tRunToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            var tAirToRun = AddImmediateTransition(stAir, stRun);
            tAirToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tAirToRun.AddCondition(AnimatorConditionMode.If, 0f, "MoveInput");
            tAirToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tAirToCrouch = AddImmediateTransition(stAir, stCrouch);
            tAirToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tAirToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            var tAirToLand = AddImmediateTransition(stAir, stLand);
            tAirToLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            var tLandToAir = AddImmediateTransition(stLand, stAir);
            tLandToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            var tLandToCrouch = AddImmediateTransition(stLand, stCrouch);
            tLandToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tLandToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            var tLandToRun = AddImmediateTransition(stLand, stRun);
            tLandToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tLandToRun.AddCondition(AnimatorConditionMode.If, 0f, "MoveInput");
            tLandToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tLandToIdle = stLand.AddTransition(stIdle);
            tLandToIdle.hasExitTime = true;
            tLandToIdle.exitTime = 1.0f;
            tLandToIdle.duration = 0f;

            var tIdleToCrouch = AddImmediateTransition(stIdle, stCrouch);
            tIdleToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tIdleToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            var tRunToCrouch = AddImmediateTransition(stRun, stCrouch);
            tRunToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tRunToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            var tCrouchToAir = AddImmediateTransition(stCrouch, stAir);
            tCrouchToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            var tCrouchToRun = AddImmediateTransition(stCrouch, stRun);
            tCrouchToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tCrouchToRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");
            tCrouchToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tCrouchToIdle = AddImmediateTransition(stCrouch, stIdle);
            tCrouchToIdle.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tCrouchToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsCrouching");

            void ConfigureSlashState(AnimatorState stSlash, int dirValue, bool allowEarlyAirExit)
            {
                var tAny = sm.AddAnyStateTransition(stSlash);
                tAny.hasExitTime = false;
                tAny.duration = 0f;
                tAny.exitTime = 0f;
                tAny.canTransitionToSelf = true;
                tAny.AddCondition(AnimatorConditionMode.If, 0f, "Attack");
                tAny.AddCondition(AnimatorConditionMode.Equals, dirValue, "AttackDir");
                tAny.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

                var tCancel = AddImmediateTransition(stSlash, stIdle);
                tCancel.AddCondition(AnimatorConditionMode.If, 0f, "CancelAttack");

                if (allowEarlyAirExit)
                {
                    var tEarlyAir = stSlash.AddTransition(stAir);
                    tEarlyAir.hasExitTime = true;
                    tEarlyAir.exitTime = 0.58f;
                    tEarlyAir.duration = 0f;
                    tEarlyAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
                }

                var tEarlyRun = stSlash.AddTransition(stRun);
                tEarlyRun.hasExitTime = true;
                tEarlyRun.exitTime = 0.58f;
                tEarlyRun.duration = 0f;
                tEarlyRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                tEarlyRun.AddCondition(AnimatorConditionMode.If, 0f, "MoveInput");
                tEarlyRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

                var tEndAir = stSlash.AddTransition(stAir);
                tEndAir.hasExitTime = true;
                tEndAir.exitTime = 1.0f;
                tEndAir.duration = 0f;
                tEndAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

                var tEndRun = stSlash.AddTransition(stRun);
                tEndRun.hasExitTime = true;
                tEndRun.exitTime = 1.0f;
                tEndRun.duration = 0f;
                tEndRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
                tEndRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

                var tEndIdle = stSlash.AddTransition(stIdle);
                tEndIdle.hasExitTime = true;
                tEndIdle.exitTime = 1.0f;
                tEndIdle.duration = 0f;
            }

            ConfigureSlashState(stSlash1, 0, allowEarlyAirExit: true);
            ConfigureSlashState(stSlashUp, 1, allowEarlyAirExit: false);
            ConfigureSlashState(stSlashDown, 2, allowEarlyAirExit: false);
            ConfigureSlashState(stDashSlash, 3, allowEarlyAirExit: false);
            ConfigureSlashState(stSlash2, 4, allowEarlyAirExit: true);
            ConfigureSlashState(stSlash3, 5, allowEarlyAirExit: true);
            ConfigureSlashState(stSlash4, 6, allowEarlyAirExit: true);

            var tAnyDeath = sm.AddAnyStateTransition(stDeath);
            tAnyDeath.hasExitTime = false;
            tAnyDeath.duration = 0f;
            tAnyDeath.exitTime = 0f;
            tAnyDeath.canTransitionToSelf = false;
            tAnyDeath.AddCondition(AnimatorConditionMode.If, 0f, "Die");

            var tDeathToIdle = AddImmediateTransition(stDeath, stIdle);
            tDeathToIdle.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var tAnySlide = sm.AddAnyStateTransition(stSlide);
            tAnySlide.hasExitTime = false;
            tAnySlide.duration = 0f;
            tAnySlide.exitTime = 0f;
            tAnySlide.canTransitionToSelf = true;
            tAnySlide.AddCondition(AnimatorConditionMode.If, 0f, "Dodge");
            tAnySlide.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var tSlideCancel = AddImmediateTransition(stSlide, stIdle);
            tSlideCancel.AddCondition(AnimatorConditionMode.If, 0f, "CancelDodge");

            var tSlideAir = AddImmediateTransition(stSlide, stAir);
            tSlideAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDodging");
            tSlideAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            var tSlideEarlyRun = stSlide.AddTransition(stRun);
            tSlideEarlyRun.hasExitTime = true;
            tSlideEarlyRun.exitTime = 0.72f;
            tSlideEarlyRun.duration = 0f;
            tSlideEarlyRun.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDodging");
            tSlideEarlyRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tSlideEarlyRun.AddCondition(AnimatorConditionMode.If, 0f, "MoveInput");
            tSlideEarlyRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tSlideEndIdle = stSlide.AddTransition(stIdle);
            tSlideEndIdle.hasExitTime = true;
            tSlideEndIdle.exitTime = 1.0f;
            tSlideEndIdle.duration = 0f;

            var tAirToWallSlide = AddImmediateTransition(stAir, stWallSlide);
            tAirToWallSlide.AddCondition(AnimatorConditionMode.If, 0f, "IsWallSliding");
            tAirToWallSlide.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            tAirToWallSlide.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDodging");

            var tWallSlideToRun = AddImmediateTransition(stWallSlide, stRun);
            tWallSlideToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tWallSlideToRun.AddCondition(AnimatorConditionMode.If, 0f, "MoveInput");
            tWallSlideToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tWallSlideToCrouch = AddImmediateTransition(stWallSlide, stCrouch);
            tWallSlideToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tWallSlideToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            var tWallSlideToLand = AddImmediateTransition(stWallSlide, stLand);
            tWallSlideToLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            var tWallSlideToAir = AddImmediateTransition(stWallSlide, stAir);
            tWallSlideToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsWallSliding");
            tWallSlideToAir.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");

            var tAnyWallJump = sm.AddAnyStateTransition(stWallJump);
            tAnyWallJump.hasExitTime = false;
            tAnyWallJump.duration = 0f;
            tAnyWallJump.exitTime = 0f;
            tAnyWallJump.canTransitionToSelf = true;
            tAnyWallJump.AddCondition(AnimatorConditionMode.If, 0f, "WallJump");
            tAnyWallJump.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDead");

            var tWallJumpToWallSlide = AddImmediateTransition(stWallJump, stWallSlide);
            tWallJumpToWallSlide.AddCondition(AnimatorConditionMode.If, 0f, "IsWallSliding");
            tWallJumpToWallSlide.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsGrounded");
            tWallJumpToWallSlide.AddCondition(AnimatorConditionMode.IfNot, 0f, "IsDodging");

            var tWallJumpToRun = AddImmediateTransition(stWallJump, stRun);
            tWallJumpToRun.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tWallJumpToRun.AddCondition(AnimatorConditionMode.If, 0f, "MoveInput");
            tWallJumpToRun.AddCondition(AnimatorConditionMode.Greater, 0.1f, "Speed");

            var tWallJumpToCrouch = AddImmediateTransition(stWallJump, stCrouch);
            tWallJumpToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");
            tWallJumpToCrouch.AddCondition(AnimatorConditionMode.If, 0f, "IsCrouching");

            var tWallJumpToLand = AddImmediateTransition(stWallJump, stLand);
            tWallJumpToLand.AddCondition(AnimatorConditionMode.If, 0f, "IsGrounded");

            var tWallJumpToAir = stWallJump.AddTransition(stAir);
            tWallJumpToAir.hasExitTime = true;
            tWallJumpToAir.exitTime = 1.0f;
            tWallJumpToAir.duration = 0f;

            EditorUtility.SetDirty(controller);
        }
    }
}
