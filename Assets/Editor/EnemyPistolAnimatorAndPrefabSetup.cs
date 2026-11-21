#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CROW.Enemy;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Crow.EditorTools
{
    /// <summary>
    /// Enemy_Pistol 7종 스프라이트 시트(Idle, Walk, Run,Windup/Attack, Jump, Fall, Death — 그로기 제외)를 기반으로
    /// AnimationClip 8종과 AnimatorController를 생성하고 Enemy_Pistol.prefab에 바인딩합니다.
    /// </summary>
    public static class EnemyPistolAnimatorAndPrefabSetup
    {
        private const string AnimDir = "Assets/Animations/Enemies/Pistol";
        private const string IdleSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Idle.png";
        private const string WalkSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Walk.png";
        private const string RunSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Run.png";
        private const string AttackSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Attack.png";
        private const string JumpSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Jump.png";
        private const string FallSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Fall.png";
        private const string DeathSheetPath = "Assets/Sprites/Enemies/Pistol/Sheets/Enemy_Pistol_Death.png";

        private const string IdleClipPath = AnimDir + "/Enemy_Pistol_Idle.anim";
        private const string WalkClipPath = AnimDir + "/Enemy_Pistol_Walk.anim";
        private const string RunClipPath = AnimDir + "/Enemy_Pistol_Run.anim";
        private const string WindupClipPath = AnimDir + "/Enemy_Pistol_Windup.anim";
        private const string AttackClipPath = AnimDir + "/Enemy_Pistol_Attack.anim";
        private const string JumpClipPath = AnimDir + "/Enemy_Pistol_Jump.anim";
        private const string FallClipPath = AnimDir + "/Enemy_Pistol_Fall.anim";
        private const string DeathClipPath = AnimDir + "/Enemy_Pistol_Death.anim";
        private const string ControllerPath = AnimDir + "/Enemy_Pistol_Animator.controller";

        private const string PrefabPath = "Assets/Prefabs/Enemy_Pistol.prefab";
        private const string SpriteLitMatGuid = "a97c105638bdf8b4a8650670310a4cd3";

        [MenuItem("Crow/Sprites/Wire Enemy Pistol Clips, Animator & Prefab")]
        public static void SetupAll()
        {
            if (!Directory.Exists(AnimDir))
            {
                Directory.CreateDirectory(AnimDir);
            }

            Sprite[] idleSprites = LoadSortedSprites(IdleSheetPath);
            Sprite[] walkSprites = LoadSortedSprites(WalkSheetPath);
            Sprite[] runSprites = LoadSortedSprites(RunSheetPath);
            Sprite[] attackSprites = LoadSortedSprites(AttackSheetPath);
            Sprite[] jumpSprites = LoadSortedSprites(JumpSheetPath);
            Sprite[] fallSprites = LoadSortedSprites(FallSheetPath);
            Sprite[] deathSprites = LoadSortedSprites(DeathSheetPath);

            if (idleSprites.Length < 2 || walkSprites.Length < 6 || runSprites.Length < 6 ||
                attackSprites.Length < 6 || jumpSprites.Length < 4 || fallSprites.Length < 4 ||
                deathSprites.Length < 6)
            {
                Debug.LogError(
                    $"[EnemyPistolAnimatorAndPrefabSetup] Missing sliced sprites! " +
                    $"idle={idleSprites.Length}, walk={walkSprites.Length}, run={runSprites.Length}, " +
                    $"attack={attackSprites.Length}, jump={jumpSprites.Length}, fall={fallSprites.Length}, " +
                    $"death={deathSprites.Length}");
                return;
            }

            // 1. Idle clip: 2 frames, subtle breathing cycle (~0.9s loop)
            AnimationClip idleClip = CreateOrUpdateSpriteClip(
                IdleClipPath,
                8f,
                true,
                new[] { 0f, 0.5f, 0.875f },
                new[] { idleSprites[0], idleSprites[1], idleSprites[0] }
            );

            // 2. Walk clip (Patrol): 6 frames @ 10 FPS (0.60s loop)
            AnimationClip walkClip = CreateUniformSpriteClip(WalkClipPath, 10f, true, walkSprites);

            // 3. Run clip (Chase / Retreat): 6 frames @ 15 FPS (0.40s sprint cycle)
            AnimationClip runClip = CreateUniformSpriteClip(RunClipPath, 15f, true, runSprites);

            // 4. Windup clip (DummyShooterEnemy.windupDuration = 0.22s):
            //    F1(0.00s: Draw & Bring Support Hand) -> F2(0.09s..0.22s: Two-Handed Locked Aim Hold)
            AnimationClip windupClip = CreateOrUpdateSpriteClip(
                WindupClipPath,
                30f,
                false,
                new[] { 0f, 0.09f, 0.22f },
                new[] { attackSprites[0], attackSprites[1], attackSprites[1] }
            );

            // 5. Attack clip (DummyShooterEnemy recovery = 0.16s):
            //    F3(0.00s: Muzzle Flash + Casing Eject) -> F4(0.04s: Recoil Peak + Smoke) ->
            //    F5(0.09s: Re-Level Aim) -> F6(0.13s..0.16s: Lower to Ready)
            AnimationClip attackClip = CreateOrUpdateSpriteClip(
                AttackClipPath,
                30f,
                false,
                new[] { 0f, 0.04f, 0.09f, 0.13f, 0.16f },
                new[] { attackSprites[2], attackSprites[3], attackSprites[4], attackSprites[5], attackSprites[5] }
            );

            // 6. Jump clip: 4 frames (F1 Crouch -> F2 Launch -> F3 Ascent -> F4 Apex hold)
            AnimationClip jumpClip = CreateOrUpdateSpriteClip(
                JumpClipPath,
                30f,
                false,
                new[] { 0f, 0.06f, 0.18f, 0.30f, 0.38f },
                new[] { jumpSprites[0], jumpSprites[1], jumpSprites[2], jumpSprites[3], jumpSprites[3] }
            );

            // 7. Fall clip: 4 frames @ 10 FPS (0.40s loop while descending)
            AnimationClip fallClip = CreateUniformSpriteClip(FallClipPath, 10f, true, fallSprites);

            // 8. Death clip: 6 frames @ 12 FPS (0.50s non-looping collapse & hold on F6 corpse)
            AnimationClip deathClip = CreateUniformSpriteClip(DeathClipPath, 12f, false, deathSprites);

            // 9. Build AnimatorController (MoveState: 0=Idle, 1=Walk, 2=Run, 3=Windup, 4=Attack, 6=Jump, 7=Fall, 8=Death)
            AnimatorController controller = BuildAnimatorController(
                ControllerPath,
                idleClip,
                walkClip,
                runClip,
                windupClip,
                attackClip,
                jumpClip,
                fallClip,
                deathClip
            );

            // 10. Wire Enemy_Pistol.prefab
            WireEnemyPistolPrefab(idleSprites[0], controller);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log("[EnemyPistolAnimatorAndPrefabSetup] Wired 8 Enemy_Pistol clips, AnimatorController (no Groggy), and Enemy_Pistol.prefab.");
        }

        private static Sprite[] LoadSortedSprites(string sheetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
            List<Sprite> sprites = new List<Sprite>();
            foreach (Object obj in all)
            {
                if (obj is Sprite s)
                {
                    sprites.Add(s);
                }
            }
            return sprites.OrderBy(s => ExtractTrailingIndex(s.name)).ToArray();
        }

        private static int ExtractTrailingIndex(string name)
        {
            int idx = name.LastIndexOf('_');
            if (idx >= 0 && idx + 1 < name.Length && int.TryParse(name.Substring(idx + 1), out int val))
            {
                return val;
            }
            return 0;
        }

        private static AnimationClip CreateUniformSpriteClip(string clipPath, float fps, bool loop, Sprite[] sprites)
        {
            float[] times = new float[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                times[i] = i / fps;
            }
            return CreateOrUpdateSpriteClip(clipPath, fps, loop, times, sprites);
        }

        private static AnimationClip CreateOrUpdateSpriteClip(string clipPath, float fps, bool loop, float[] times, Sprite[] sprites)
        {
            AnimationClip clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(clipPath);
            bool isNew = false;
            if (clip == null)
            {
                clip = new AnimationClip();
                isNew = true;
            }
            else
            {
                clip.ClearCurves();
            }

            clip.frameRate = fps;

            EditorCurveBinding spriteBinding = new EditorCurveBinding
            {
                type = typeof(SpriteRenderer),
                path = "",
                propertyName = "m_Sprite"
            };

            ObjectReferenceKeyframe[] keys = new ObjectReferenceKeyframe[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                keys[i] = new ObjectReferenceKeyframe
                {
                    time = times[i],
                    value = sprites[i]
                };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, spriteBinding, keys);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew)
            {
                AssetDatabase.CreateAsset(clip, clipPath);
            }
            else
            {
                EditorUtility.SetDirty(clip);
            }

            return clip;
        }

        private static AnimatorController BuildAnimatorController(
            string path,
            AnimationClip idleClip,
            AnimationClip walkClip,
            AnimationClip runClip,
            AnimationClip windupClip,
            AnimationClip attackClip,
            AnimationClip jumpClip,
            AnimationClip fallClip,
            AnimationClip deathClip)
        {
            AnimatorController controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
            {
                controller = AnimatorController.CreateAnimatorControllerAtPath(path);
            }
            for (int i = controller.parameters.Length - 1; i >= 0; i--)
            {
                controller.RemoveParameter(i);
            }
            // MoveState: 0 = Idle, 1 = Walk(Patrol), 2 = Run(Chase), 3 = Windup, 4 = Attack, 6 = Jump, 7 = Fall, 8 = Death
            controller.AddParameter("MoveState", AnimatorControllerParameterType.Int);
            controller.AddParameter("CancelAttack", AnimatorControllerParameterType.Trigger);

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (var tr in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(tr);
            foreach (var et in sm.entryTransitions.ToArray()) sm.RemoveEntryTransition(et);
            foreach (var child in sm.states.ToArray()) sm.RemoveState(child.state);
            foreach (var childSm in sm.stateMachines.ToArray()) sm.RemoveStateMachine(childSm.stateMachine);

            AnimatorState idleState = sm.AddState("Enemy_Pistol_Idle", new Vector3(260, 40, 0));
            idleState.motion = idleClip;
            sm.defaultState = idleState;

            AnimatorState walkState = sm.AddState("Enemy_Pistol_Walk", new Vector3(540, -60, 0));
            walkState.motion = walkClip;

            AnimatorState runState = sm.AddState("Enemy_Pistol_Run", new Vector3(540, 140, 0));
            runState.motion = runClip;

            AnimatorState windupState = sm.AddState("Enemy_Pistol_Windup", new Vector3(260, 260, 0));
            windupState.motion = windupClip;

            AnimatorState attackState = sm.AddState("Enemy_Pistol_Attack", new Vector3(540, 260, 0));
            attackState.motion = attackClip;

            AnimatorState jumpState = sm.AddState("Enemy_Pistol_Jump", new Vector3(260, -140, 0));
            jumpState.motion = jumpClip;

            AnimatorState fallState = sm.AddState("Enemy_Pistol_Fall", new Vector3(540, -160, 0));
            fallState.motion = fallClip;

            AnimatorState deathState = sm.AddState("Enemy_Pistol_Death", new Vector3(20, 360, 0));
            deathState.motion = deathClip;

            // Locomotion mutual transitions (Idle=0, Walk=1, Run=2, Jump=6, Fall=7)
            AnimatorState[] locoStates = { idleState, walkState, runState, jumpState, fallState };
            int[] locoValues = { 0, 1, 2, 6, 7 };

            for (int i = 0; i < locoStates.Length; i++)
            {
                for (int j = 0; j < locoStates.Length; j++)
                {
                    if (i == j) continue;
                    AddInstantMoveStateTransition(locoStates[i], locoStates[j], locoValues[j]);
                }
            }

            // AnyState -> Windup (MoveState == 3)
            AnimatorStateTransition anyToWindup = sm.AddAnyStateTransition(windupState);
            anyToWindup.hasExitTime = false;
            anyToWindup.duration = 0f;
            anyToWindup.canTransitionToSelf = false;
            anyToWindup.AddCondition(AnimatorConditionMode.Equals, 3, "MoveState");

            // AnyState -> Attack (MoveState == 4)
            AnimatorStateTransition anyToAttack = sm.AddAnyStateTransition(attackState);
            anyToAttack.hasExitTime = false;
            anyToAttack.duration = 0f;
            anyToAttack.canTransitionToSelf = false;
            anyToAttack.AddCondition(AnimatorConditionMode.Equals, 4, "MoveState");

            // AnyState -> Death (MoveState == 8)
            AnimatorStateTransition anyToDeath = sm.AddAnyStateTransition(deathState);
            anyToDeath.hasExitTime = false;
            anyToDeath.duration = 0f;
            anyToDeath.canTransitionToSelf = false;
            anyToDeath.AddCondition(AnimatorConditionMode.Equals, 8, "MoveState");

            // Windup -> Attack (MoveState == 4)
            AddInstantMoveStateTransition(windupState, attackState, 4);

            // Windup -> Idle (cancelled or MoveState == 0)
            AnimatorStateTransition windupCancel = windupState.AddTransition(idleState);
            windupCancel.hasExitTime = false;
            windupCancel.duration = 0f;
            windupCancel.AddCondition(AnimatorConditionMode.If, 0, "CancelAttack");
            AddInstantMoveStateTransition(windupState, idleState, 0);

            // Attack -> Idle / Walk / Run / Jump / Fall when state changes
            AnimatorStateTransition attackCancel = attackState.AddTransition(idleState);
            attackCancel.hasExitTime = false;
            attackCancel.duration = 0f;
            attackCancel.AddCondition(AnimatorConditionMode.If, 0, "CancelAttack");
            AddInstantMoveStateTransition(attackState, idleState, 0);
            AddInstantMoveStateTransition(attackState, walkState, 1);
            AddInstantMoveStateTransition(attackState, runState, 2);
            AddInstantMoveStateTransition(attackState, jumpState, 6);
            AddInstantMoveStateTransition(attackState, fallState, 7);

            // Death -> Idle (on Respawn reset)
            AddInstantMoveStateTransition(deathState, idleState, 0);

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        }

        private static void AddInstantMoveStateTransition(AnimatorState from, AnimatorState to, int stateValue)
        {
            AnimatorStateTransition t = from.AddTransition(to);
            t.hasExitTime = false;
            t.duration = 0f;
            t.AddCondition(AnimatorConditionMode.Equals, stateValue, "MoveState");
        }

        private static void WireEnemyPistolPrefab(Sprite defaultSprite, AnimatorController controller)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(PrefabPath);
            if (root == null)
            {
                Debug.LogError($"[EnemyPistolAnimatorAndPrefabSetup] Could not load prefab at {PrefabPath}");
                return;
            }

            try
            {
                Transform visualRoot = root.transform.Find("VisualRoot");
                if (visualRoot == null)
                {
                    Debug.LogError("[EnemyPistolAnimatorAndPrefabSetup] VisualRoot not found in Enemy_Pistol.prefab");
                    return;
                }

                // Hide legacy geometric proxy meshes (Body, EyeVisor)
                string[] legacyMeshes = { "Body", "EyeVisor" };
                foreach (string childName in legacyMeshes)
                {
                    Transform child = visualRoot.Find(childName);
                    if (child != null)
                    {
                        child.gameObject.SetActive(false);
                    }
                }

                // Keep Weapon_Gun active so its LineRenderer (aimLaser) works, but hide its 3D proxy MeshRenderer
                Transform weaponGun = visualRoot.Find("Weapon_Gun");
                if (weaponGun != null)
                {
                    weaponGun.gameObject.SetActive(true);
                    MeshRenderer gunMesh = weaponGun.GetComponent<MeshRenderer>();
                    if (gunMesh != null)
                    {
                        gunMesh.enabled = false;
                    }
                }

                // Create or update PistolSprite child
                Transform spriteTr = visualRoot.Find("PistolSprite");
                GameObject spriteGo;
                if (spriteTr == null)
                {
                    spriteGo = new GameObject("PistolSprite");
                    spriteTr = spriteGo.transform;
                    spriteTr.SetParent(visualRoot, false);
                }
                else
                {
                    spriteGo = spriteTr.gameObject;
                    spriteGo.SetActive(true);
                }

                spriteGo.layer = root.layer;
                // VisualRoot is at y = 0.675, BoxCollider2D bottom (with edgeRadius 0.04) is at y = 0.00.
                // Positioning PistolSprite at y = -0.68 places the bottom-center pivot right on the ground.
                spriteTr.localPosition = new Vector3(0f, -0.68f, 0f);
                spriteTr.localRotation = Quaternion.identity;
                // 55px character height at 64 PPU = 0.859375 units -> scale 2.15x = ~1.85 units tall (matches Enemy_Knife & Enemy_Baton)
                spriteTr.localScale = new Vector3(2.15f, 2.15f, 1f);

                SpriteRenderer sr = spriteGo.GetComponent<SpriteRenderer>();
                if (sr == null) sr = spriteGo.AddComponent<SpriteRenderer>();
                sr.sprite = defaultSprite;
                sr.color = Color.white;
                sr.sortingLayerName = "Default";
                sr.sortingOrder = 10;

                string matPath = AssetDatabase.GUIDToAssetPath(SpriteLitMatGuid);
                if (!string.IsNullOrEmpty(matPath))
                {
                    Material litMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (litMat != null)
                    {
                        sr.sharedMaterial = litMat;
                    }
                }

                Animator anim = spriteGo.GetComponent<Animator>();
                if (anim == null) anim = spriteGo.AddComponent<Animator>();
                anim.runtimeAnimatorController = controller;
                anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                anim.applyRootMotion = false;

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
