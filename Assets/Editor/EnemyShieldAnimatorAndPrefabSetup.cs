#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using CROW.Enemy;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor
{
    /// <summary>
    /// Creates all 11 Enemy_Shield AnimationClips (Idle, Walk, Run, Windup, Attack, Groggy, Jump, Fall, Block, Repel, Death),
    /// builds Enemy_Shield_Animator.controller, and binds ShieldSprite (SpriteRenderer + Animator) into Assets/Prefabs/Enemy_Shield.prefab.
    /// Does not modify any scene objects directly.
    /// </summary>
    public static class EnemyShieldAnimatorAndPrefabSetup
    {
        private const string SheetDir = "Assets/Sprites/Enemies/Shield/Sheets";
        private const string AnimDir = "Assets/Animations/Enemies/Shield";
        private const string ControllerPath = AnimDir + "/Enemy_Shield_Animator.controller";
        private const string PrefabPath = "Assets/Prefabs/Enemy_Shield.prefab";
        private const string SpriteLitMatGuid = "a97c105638bdf8b4a8650670310a4cd3";

        [MenuItem("Crow/Sprites/Wire Enemy Shield Clips, Animator & Prefab")]
        public static void ApplyAll()
        {
            if (!Directory.Exists(AnimDir))
            {
                Directory.CreateDirectory(AnimDir);
                AssetDatabase.Refresh();
            }

            Sprite[] idleSprites = LoadSprites(SheetDir + "/Enemy_Shield_Idle.png", 2);
            Sprite[] walkSprites = LoadSprites(SheetDir + "/Enemy_Shield_Walk.png", 6);
            Sprite[] runSprites = LoadSprites(SheetDir + "/Enemy_Shield_Run.png", 6);
            Sprite[] attackSprites = LoadSprites(SheetDir + "/Enemy_Shield_Attack.png", 6);
            Sprite[] groggySprites = LoadSprites(SheetDir + "/Enemy_Shield_Groggy.png", 6);
            Sprite[] jumpSprites = LoadSprites(SheetDir + "/Enemy_Shield_Jump.png", 4);
            Sprite[] fallSprites = LoadSprites(SheetDir + "/Enemy_Shield_Fall.png", 4);
            Sprite[] blockSprites = LoadSprites(SheetDir + "/Enemy_Shield_Block.png", 4);
            Sprite[] repelSprites = LoadSprites(SheetDir + "/Enemy_Shield_Repel.png", 4);
            Sprite[] deathSprites = LoadSprites(SheetDir + "/Enemy_Shield_Death.png", 6);

            AnimationClip idleClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Idle.anim", "Enemy_Shield_Idle", 8f, true, new[]
            {
                (0.00f, idleSprites[0]),
                (0.375f, idleSprites[1]),
                (0.75f, idleSprites[0])
            });

            AnimationClip walkClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Walk.anim", "Enemy_Shield_Walk", 10f, true, new[]
            {
                (0.00f, walkSprites[0]),
                (0.10f, walkSprites[1]),
                (0.20f, walkSprites[2]),
                (0.30f, walkSprites[3]),
                (0.40f, walkSprites[4]),
                (0.50f, walkSprites[5])
            });

            AnimationClip runClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Run.anim", "Enemy_Shield_Run", 12f, true, new[]
            {
                (0.00f, runSprites[0]),
                (1f / 12f, runSprites[1]),
                (2f / 12f, runSprites[2]),
                (3f / 12f, runSprites[3]),
                (4f / 12f, runSprites[4]),
                (5f / 12f, runSprites[5])
            });

            // Matches EnemyShield bashWindupDuration = 0.18f (F0..F1 windup coil)
            AnimationClip windupClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Windup.anim", "Enemy_Shield_Windup", 30f, false, new[]
            {
                (0.00f, attackSprites[0]),
                (0.08f, attackSprites[1]),
                (0.18f, attackSprites[1])
            });

            // Matches EnemyShield bashDashDuration = 0.20f (F2 ram peak -> F3 follow-through -> F4..F5 brace recovery)
            AnimationClip attackClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Attack.anim", "Enemy_Shield_Attack", 30f, false, new[]
            {
                (0.00f, attackSprites[2]),
                (0.06f, attackSprites[3]),
                (0.14f, attackSprites[4]),
                (0.20f, attackSprites[5]),
                (0.26f, attackSprites[5])
            });

            // Matches EnemyShield dashSlashGuardBreakDuration = 1.50f (remains collapsed & defenseless across full Groggy duration)
            AnimationClip groggyClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Groggy.anim", "Enemy_Shield_Groggy", 30f, false, new[]
            {
                (0.00f, groggySprites[0]),
                (0.08f, groggySprites[1]),
                (0.20f, groggySprites[2]),
                (0.50f, groggySprites[3]),
                (0.95f, groggySprites[4]),
                (1.30f, groggySprites[5]),
                (1.50f, groggySprites[5])
            });

            AnimationClip jumpClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Jump.anim", "Enemy_Shield_Jump", 30f, false, new[]
            {
                (0.00f, jumpSprites[0]),
                (0.06f, jumpSprites[1]),
                (0.14f, jumpSprites[2]),
                (0.24f, jumpSprites[3]),
                (0.38f, jumpSprites[3])
            });

            AnimationClip fallClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Fall.anim", "Enemy_Shield_Fall", 10f, true, new[]
            {
                (0.00f, fallSprites[0]),
                (0.10f, fallSprites[1]),
                (0.20f, fallSprites[2]),
                (0.30f, fallSprites[3])
            });

            // MoveState = 9: Frontal Attack Blocked (spark burst + brace recoil -> recover)
            AnimationClip blockClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Block.anim", "Enemy_Shield_Block", 30f, false, new[]
            {
                (0.00f, blockSprites[0]),
                (0.06f, blockSprites[1]),
                (0.12f, blockSprites[2]),
                (0.18f, blockSprites[3]),
                (0.24f, blockSprites[3])
            });

            // MoveState = 10: Dodge Catch Repel Shove (instant check + cyan repulsion wave -> recover)
            AnimationClip repelClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Repel.anim", "Enemy_Shield_Repel", 30f, false, new[]
            {
                (0.00f, repelSprites[0]),
                (0.07f, repelSprites[1]),
                (0.15f, repelSprites[2]),
                (0.22f, repelSprites[3]),
                (0.28f, repelSprites[3])
            });

            AnimationClip deathClip = CreateOrUpdateClip(AnimDir + "/Enemy_Shield_Death.anim", "Enemy_Shield_Death", 12f, false, new[]
            {
                (0.00f, deathSprites[0]),
                (1f / 12f, deathSprites[1]),
                (2f / 12f, deathSprites[2]),
                (3f / 12f, deathSprites[3]),
                (4f / 12f, deathSprites[4]),
                (5f / 12f, deathSprites[5])
            });

            AnimatorController controller = BuildController(
                idleClip, walkClip, runClip, windupClip, attackClip,
                groggyClip, jumpClip, fallClip, blockClip, repelClip, deathClip);

            WirePrefab(controller, idleSprites[0]);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[EnemyShieldAnimatorAndPrefabSetup] Wired 11 clips -> {ControllerPath} & {PrefabPath} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static Sprite[] LoadSprites(string path, int expectedMin)
        {
            Sprite[] sprites = AssetDatabase.LoadAllAssetsAtPath(path)
                .OfType<Sprite>()
                .OrderBy(s => s.rect.x)
                .ToArray();
            if (sprites.Length < expectedMin)
            {
                throw new InvalidOperationException($"Expected >= {expectedMin} sprites at {path}, found {sprites.Length}.");
            }
            return sprites;
        }

        private static AnimationClip CreateOrUpdateClip(
            string relPath, string clipName, float sampleRate, bool loopTime, (float time, Sprite sprite)[] keys)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(relPath);
            bool isNew = clip == null;
            if (isNew)
            {
                clip = new AnimationClip { name = clipName };
            }
            else
            {
                clip.ClearCurves();
            }

            clip.frameRate = sampleRate;
            EditorCurveBinding binding = EditorCurveBinding.PPtrCurve(string.Empty, typeof(SpriteRenderer), "m_Sprite");
            ObjectReferenceKeyframe[] keyframes = new ObjectReferenceKeyframe[keys.Length];
            for (int i = 0; i < keys.Length; i++)
            {
                keyframes[i] = new ObjectReferenceKeyframe { time = keys[i].time, value = keys[i].sprite };
            }
            AnimationUtility.SetObjectReferenceCurve(clip, binding, keyframes);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loopTime;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew) AssetDatabase.CreateAsset(clip, relPath);
            else EditorUtility.SetDirty(clip);

            return clip;
        }

        private static AnimatorController BuildController(
            AnimationClip idleClip,
            AnimationClip walkClip,
            AnimationClip runClip,
            AnimationClip windupClip,
            AnimationClip attackClip,
            AnimationClip groggyClip,
            AnimationClip jumpClip,
            AnimationClip fallClip,
            AnimationClip blockClip,
            AnimationClip repelClip,
            AnimationClip deathClip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(ControllerPath);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
            }

            for (int i = controller.parameters.Length - 1; i >= 0; i--)
            {
                controller.RemoveParameter(i);
            }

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

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (var tr in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(tr);
            foreach (var child in sm.states.ToArray()) sm.RemoveState(child.state);

            AnimatorState idleState = sm.AddState("Enemy_Shield_Idle", new Vector3(260f, 0f, 0f));
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            AnimatorState walkState = sm.AddState("Enemy_Shield_Walk", new Vector3(260f, 70f, 0f));
            walkState.motion = walkClip;

            AnimatorState runState = sm.AddState("Enemy_Shield_Run", new Vector3(260f, 140f, 0f));
            runState.motion = runClip;

            AnimatorState windupState = sm.AddState("Enemy_Shield_Windup", new Vector3(540f, 30f, 0f));
            windupState.motion = windupClip;

            AnimatorState attackState = sm.AddState("Enemy_Shield_Attack", new Vector3(540f, 110f, 0f));
            attackState.motion = attackClip;

            AnimatorState groggyState = sm.AddState("Enemy_Shield_Groggy", new Vector3(540f, 190f, 0f));
            groggyState.motion = groggyClip;

            AnimatorState jumpState = sm.AddState("Enemy_Shield_Jump", new Vector3(260f, 220f, 0f));
            jumpState.motion = jumpClip;

            AnimatorState fallState = sm.AddState("Enemy_Shield_Fall", new Vector3(260f, 290f, 0f));
            fallState.motion = fallClip;

            AnimatorState deathState = sm.AddState("Enemy_Shield_Death", new Vector3(540f, 270f, 0f));
            deathState.motion = deathClip;

            AnimatorState blockState = sm.AddState("Enemy_Shield_Block", new Vector3(540f, 350f, 0f));
            blockState.motion = blockClip;

            AnimatorState repelState = sm.AddState("Enemy_Shield_Repel", new Vector3(540f, 430f, 0f));
            repelState.motion = repelClip;

            void AddAnyTransition(AnimatorState target, int moveStateValue)
            {
                AnimatorStateTransition tr = sm.AddAnyStateTransition(target);
                tr.hasExitTime = false;
                tr.duration = 0f;
                tr.canTransitionToSelf = false;
                tr.AddCondition(AnimatorConditionMode.Equals, moveStateValue, "MoveState");
            }

            AddAnyTransition(walkState, 1);
            AddAnyTransition(runState, 2);
            AddAnyTransition(windupState, 3);
            AddAnyTransition(attackState, 4);
            AddAnyTransition(groggyState, 5);
            AddAnyTransition(jumpState, 6);
            AddAnyTransition(fallState, 7);
            AddAnyTransition(deathState, 8);
            AddAnyTransition(blockState, 9);
            AddAnyTransition(repelState, 10);

            void AddIdleExit(AnimatorState from, bool useCancelTrigger)
            {
                AnimatorStateTransition tr = from.AddTransition(idleState);
                tr.hasExitTime = false;
                tr.duration = 0f;
                if (useCancelTrigger) tr.AddCondition(AnimatorConditionMode.If, 0f, "CancelAttack");
                else tr.AddCondition(AnimatorConditionMode.Equals, 0, "MoveState");
            }

            AddIdleExit(walkState, false);
            AddIdleExit(runState, false);
            AddIdleExit(windupState, false);
            AddIdleExit(windupState, true);
            AddIdleExit(attackState, true);
            AddIdleExit(groggyState, false);
            AddIdleExit(groggyState, true);
            AddIdleExit(jumpState, false);
            AddIdleExit(jumpState, true);
            AddIdleExit(fallState, false);
            AddIdleExit(fallState, true);
            AddIdleExit(blockState, false);
            AddIdleExit(repelState, false);

            // Attack natural finish -> Idle when MoveState == 0 (during bashPostDelayDuration)
            AnimatorStateTransition attackDone = attackState.AddTransition(idleState);
            attackDone.hasExitTime = true;
            attackDone.exitTime = 1f;
            attackDone.hasFixedDuration = true;
            attackDone.duration = 0f;
            attackDone.AddCondition(AnimatorConditionMode.Equals, 0, "MoveState");

            // Respawn / reset exit from Death when MoveState != 8
            AnimatorStateTransition deathToIdle = deathState.AddTransition(idleState);
            deathToIdle.hasExitTime = false;
            deathToIdle.duration = 0f;
            deathToIdle.AddCondition(AnimatorConditionMode.NotEqual, 8, "MoveState");

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void WirePrefab(AnimatorController controller, Sprite defaultIdleSprite)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            try
            {
                Transform visualRoot = root.transform.Find("VisualRoot");
                if (visualRoot == null)
                {
                    throw new InvalidOperationException($"Missing VisualRoot in {PrefabPath}");
                }

                // Hide geometric proxy children under VisualRoot while preserving FrontShield, BashHitbox, Hurtbox, and StunIndicator on root
                string[] proxyNames = { "Body", "EyeVisor", "Weapon_Shield" };
                foreach (string proxyName in proxyNames)
                {
                    Transform t = visualRoot.Find(proxyName);
                    if (t != null) t.gameObject.SetActive(false);
                }

                Transform shieldSpriteTf = visualRoot.Find("ShieldSprite");
                GameObject shieldSpriteGo;
                if (shieldSpriteTf == null)
                {
                    shieldSpriteGo = new GameObject("ShieldSprite");
                    shieldSpriteGo.transform.SetParent(visualRoot, false);
                }
                else
                {
                    shieldSpriteGo = shieldSpriteTf.gameObject;
                }

                shieldSpriteGo.layer = visualRoot.gameObject.layer;
                shieldSpriteGo.transform.localPosition = new Vector3(0f, -0.68f, 0f);
                shieldSpriteGo.transform.localRotation = Quaternion.identity;
                shieldSpriteGo.transform.localScale = new Vector3(2.15f, 2.15f, 1f);
                shieldSpriteGo.SetActive(true);

                SpriteRenderer sr = shieldSpriteGo.GetComponent<SpriteRenderer>();
                if (sr == null) sr = shieldSpriteGo.AddComponent<SpriteRenderer>();
                sr.sprite = defaultIdleSprite;
                sr.color = Color.white;
                sr.sortingOrder = 10;

                string matPath = AssetDatabase.GUIDToAssetPath(SpriteLitMatGuid);
                if (!string.IsNullOrEmpty(matPath))
                {
                    Material litMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (litMat != null) sr.sharedMaterial = litMat;
                }

                Animator anim = shieldSpriteGo.GetComponent<Animator>();
                if (anim == null) anim = shieldSpriteGo.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.applyRootMotion = false;
                anim.keepAnimatorStateOnDisable = false;

                EnemyVisualFeedback feedback = root.GetComponent<EnemyVisualFeedback>();
                if (feedback != null)
                {
                    SerializedObject so = new SerializedObject(feedback);
                    so.FindProperty("visualRoot").objectReferenceValue = visualRoot;
                    so.FindProperty("spriteRenderer").objectReferenceValue = sr;
                    so.FindProperty("spriteAnimator").objectReferenceValue = anim;
                    so.FindProperty("bodyRenderer").objectReferenceValue = null;
                    so.FindProperty("visorRenderer").objectReferenceValue = null;
                    so.FindProperty("weaponRenderer").objectReferenceValue = null;
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }
    }
}
#endif
