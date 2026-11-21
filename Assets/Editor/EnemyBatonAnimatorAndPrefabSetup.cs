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
    /// Creates all Enemy_Baton AnimationClips, builds Enemy_Baton_Animator.controller,
    /// and binds BatonSprite (SpriteRenderer + Animator) into Assets/Prefabs/Enemy_Baton.prefab.
    /// Does not modify any scene objects directly.
    /// </summary>
    public static class EnemyBatonAnimatorAndPrefabSetup
    {
        private const string SheetDir = "Assets/Sprites/Enemies/Baton/Sheets";
        private const string AnimDir = "Assets/Animations/Enemies/Baton";
        private const string ControllerPath = AnimDir + "/Enemy_Baton_Animator.controller";
        private const string PrefabPath = "Assets/Prefabs/Enemy_Baton.prefab";
        private const string SpriteLitMatGuid = "a97c105638bdf8b4a8650670310a4cd3";

        [MenuItem("Crow/Sprites/Wire Enemy Baton Clips, Animator & Prefab")]
        public static void ApplyAll()
        {
            if (!Directory.Exists(AnimDir))
            {
                Directory.CreateDirectory(AnimDir);
                AssetDatabase.Refresh();
            }

            Sprite[] idleSprites = LoadSprites(SheetDir + "/Enemy_Baton_Idle.png", 2);
            Sprite[] walkSprites = LoadSprites(SheetDir + "/Enemy_Baton_Walk.png", 6);
            Sprite[] runSprites = LoadSprites(SheetDir + "/Enemy_Baton_Run.png", 6);
            Sprite[] attackSprites = LoadSprites(SheetDir + "/Enemy_Baton_Attack.png", 6);
            Sprite[] groggySprites = LoadSprites(SheetDir + "/Enemy_Baton_Groggy.png", 6);
            Sprite[] jumpSprites = LoadSprites(SheetDir + "/Enemy_Baton_Jump.png", 4);
            Sprite[] fallSprites = LoadSprites(SheetDir + "/Enemy_Baton_Fall.png", 4);
            Sprite[] guardSprites = LoadSprites(SheetDir + "/Enemy_Baton_Guard.png", 4);
            Sprite[] deathSprites = LoadSprites(SheetDir + "/Enemy_Baton_Death.png", 6);

            AnimationClip idleClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Idle.anim", "Enemy_Baton_Idle", 8f, true, new[]
            {
                (0.00f, idleSprites[0]),
                (0.25f, idleSprites[1]),
                (0.50f, idleSprites[0])
            });

            AnimationClip walkClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Walk.anim", "Enemy_Baton_Walk", 10f, true, new[]
            {
                (0.00f, walkSprites[0]),
                (0.10f, walkSprites[1]),
                (0.20f, walkSprites[2]),
                (0.30f, walkSprites[3]),
                (0.40f, walkSprites[4]),
                (0.50f, walkSprites[5])
            });

            AnimationClip runClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Run.anim", "Enemy_Baton_Run", 15f, true, new[]
            {
                (0.00f, runSprites[0]),
                (1f / 15f, runSprites[1]),
                (2f / 15f, runSprites[2]),
                (3f / 15f, runSprites[3]),
                (4f / 15f, runSprites[4]),
                (5f / 15f, runSprites[5])
            });

            AnimationClip windupClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Windup.anim", "Enemy_Baton_Windup", 30f, false, new[]
            {
                (0.00f, attackSprites[0]),
                (0.10f, attackSprites[1]),
                (0.26f, attackSprites[1]) // Matches DummyBatonEnemy windupDuration = 0.26f
            });

            AnimationClip attackClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Attack.anim", "Enemy_Baton_Attack", 30f, false, new[]
            {
                (0.00f, attackSprites[2]), // Active overhead smash + smear
                (0.06f, attackSprites[3]), // Follow-through cleave
                (0.12f, attackSprites[4]), // Recovery 1
                (0.18f, attackSprites[5]), // Guard return
                (0.24f, attackSprites[5])
            });

            AnimationClip groggyClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Groggy.anim", "Enemy_Baton_Groggy", 30f, false, new[]
            {
                (0.00f, groggySprites[0]),
                (0.08f, groggySprites[1]),
                (1.42f, groggySprites[2]),
                (1.54f, groggySprites[3]),
                (1.64f, groggySprites[4]),
                (1.72f, groggySprites[5]),
                (1.80f, groggySprites[5]) // Matches DummyBatonEnemy clashGroggyDuration = 1.8f
            });

            AnimationClip jumpClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Jump.anim", "Enemy_Baton_Jump", 30f, false, new[]
            {
                (0.00f, jumpSprites[0]),
                (0.06f, jumpSprites[1]),
                (0.14f, jumpSprites[2]),
                (0.24f, jumpSprites[3]),
                (0.38f, jumpSprites[3])
            });

            AnimationClip fallClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Fall.anim", "Enemy_Baton_Fall", 10f, true, new[]
            {
                (0.00f, fallSprites[0]),
                (0.10f, fallSprites[1]),
                (0.20f, fallSprites[2]),
                (0.30f, fallSprites[3])
            });

            AnimationClip guardClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Guard.anim", "Enemy_Baton_Guard", 30f, false, new[]
            {
                (0.00f, guardSprites[0]), // Vest impact flash + fragments
                (0.06f, guardSprites[1]), // Armor shatter recoil
                (0.12f, guardSprites[2]), // Balance recovery
                (0.18f, guardSprites[3]), // Broken-vest ready
                (0.24f, guardSprites[3])
            });

            AnimationClip deathClip = CreateOrUpdateClip(AnimDir + "/Enemy_Baton_Death.anim", "Enemy_Baton_Death", 12f, false, new[]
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
                groggyClip, jumpClip, fallClip, guardClip, deathClip);

            WirePrefab(controller, idleSprites[0]);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh(ImportAssetOptions.ForceUpdate);

            Debug.Log($"[EnemyBatonAnimatorAndPrefabSetup] Wired 10 clips -> {ControllerPath} & {PrefabPath} | SceneDirty={SceneManager.GetActiveScene().isDirty}");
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
            AnimationClip guardClip,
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

            AnimatorState idleState = sm.AddState("Enemy_Baton_Idle", new Vector3(260f, 0f, 0f));
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            AnimatorState walkState = sm.AddState("Enemy_Baton_Walk", new Vector3(260f, 70f, 0f));
            walkState.motion = walkClip;

            AnimatorState runState = sm.AddState("Enemy_Baton_Run", new Vector3(260f, 140f, 0f));
            runState.motion = runClip;

            AnimatorState windupState = sm.AddState("Enemy_Baton_Windup", new Vector3(540f, 30f, 0f));
            windupState.motion = windupClip;

            AnimatorState attackState = sm.AddState("Enemy_Baton_Attack", new Vector3(540f, 110f, 0f));
            attackState.motion = attackClip;

            AnimatorState groggyState = sm.AddState("Enemy_Baton_Groggy", new Vector3(540f, 190f, 0f));
            groggyState.motion = groggyClip;

            AnimatorState jumpState = sm.AddState("Enemy_Baton_Jump", new Vector3(260f, 220f, 0f));
            jumpState.motion = jumpClip;

            AnimatorState fallState = sm.AddState("Enemy_Baton_Fall", new Vector3(260f, 290f, 0f));
            fallState.motion = fallClip;

            AnimatorState deathState = sm.AddState("Enemy_Baton_Death", new Vector3(540f, 270f, 0f));
            deathState.motion = deathClip;

            AnimatorState guardState = sm.AddState("Enemy_Baton_Guard", new Vector3(540f, 350f, 0f));
            guardState.motion = guardClip;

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
            AddAnyTransition(guardState, 9);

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
            AddIdleExit(guardState, false);

            // Attack natural finish -> Idle when MoveState == 0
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

                // Hide geometric proxy children (matching Enemy_Knife.prefab)
                string[] proxyNames = { "Body", "EyeVisor", "Weapon_Baton" };
                foreach (string proxyName in proxyNames)
                {
                    Transform t = visualRoot.Find(proxyName);
                    if (t != null) t.gameObject.SetActive(false);
                }

                Transform batonSpriteTf = visualRoot.Find("BatonSprite");
                GameObject batonSpriteGo;
                if (batonSpriteTf == null)
                {
                    batonSpriteGo = new GameObject("BatonSprite");
                    batonSpriteGo.transform.SetParent(visualRoot, false);
                }
                else
                {
                    batonSpriteGo = batonSpriteTf.gameObject;
                }

                batonSpriteGo.layer = visualRoot.gameObject.layer;
                batonSpriteGo.transform.localPosition = new Vector3(0f, -0.68f, 0f);
                batonSpriteGo.transform.localRotation = Quaternion.identity;
                batonSpriteGo.transform.localScale = new Vector3(2.15f, 2.15f, 1f);
                batonSpriteGo.SetActive(true);

                SpriteRenderer sr = batonSpriteGo.GetComponent<SpriteRenderer>();
                if (sr == null) sr = batonSpriteGo.AddComponent<SpriteRenderer>();
                sr.sprite = defaultIdleSprite;
                sr.color = Color.white;
                sr.sortingOrder = 10;

                string matPath = AssetDatabase.GUIDToAssetPath(SpriteLitMatGuid);
                if (!string.IsNullOrEmpty(matPath))
                {
                    Material litMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (litMat != null) sr.sharedMaterial = litMat;
                }

                Animator anim = batonSpriteGo.GetComponent<Animator>();
                if (anim == null) anim = batonSpriteGo.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.keepAnimatorStateOnDisable = false;

                EnemyVisualFeedback feedback = root.GetComponent<EnemyVisualFeedback>();
                if (feedback != null)
                {
                    SerializedObject so = new SerializedObject(feedback);
                    so.FindProperty("spriteRenderer").objectReferenceValue = sr;
                    so.FindProperty("spriteAnimator").objectReferenceValue = anim;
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
