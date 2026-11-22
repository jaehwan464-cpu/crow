#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CROW.Boss;
using CROW.Combat;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Crow.Editor.Boss
{
    public static class BossStage6AnimatorAndPrefabSetup
    {
        private const string AnimDir = "Assets/Animations/Boss";
        private const string BossSheetsDir = "Assets/Sprites/Boss/Sheets";
        private const string ProjSheetsDir = "Assets/Sprites/Projectiles/Sheets";
        private const string ControllerPath = AnimDir + "/Boss_Animator.controller";

        private const string BossPrefabPath = "Assets/Prefabs/Boss_SecurityRobot.prefab";
        private const string ShockwavePrefabPath = "Assets/Prefabs/Boss_Shockwave.prefab";
        private const string ProjectilePrefabPath = "Assets/Prefabs/EnemyProjectile.prefab";
        private const string SpriteLitMatGuid = "a97c105638bdf8b4a8650670310a4cd3";

        private struct ClipSpec
        {
            public string Name;
            public float Fps;
            public bool Loop;

            public ClipSpec(string name, float fps, bool loop)
            {
                Name = name;
                Fps = fps;
                Loop = loop;
            }
        }

        private static readonly ClipSpec[] AllBossClips =
        {
            // Stage 1: Idle & Walk (8)
            new ClipSpec("Boss_Melee_Idle", 6f, true),
            new ClipSpec("Boss_Melee_NoShield_Idle", 6f, true),
            new ClipSpec("Boss_Ranged_Idle", 6f, true),
            new ClipSpec("Boss_Ranged_NoShield_Idle", 6f, true),
            new ClipSpec("Boss_Melee_Walk", 10f, true),
            new ClipSpec("Boss_Melee_NoShield_Walk", 12f, true),
            new ClipSpec("Boss_Ranged_Walk", 10f, true),
            new ClipSpec("Boss_Ranged_NoShield_Walk", 12f, true),

            // Stage 2: Switch & Mobility (12)
            new ClipSpec("Boss_Switch_ToRanged", 18f, false),
            new ClipSpec("Boss_Switch_ToMelee", 18f, false),
            new ClipSpec("Boss_Switch_NoShield_ToRanged", 20f, false),
            new ClipSpec("Boss_Switch_NoShield_ToMelee", 20f, false),
            new ClipSpec("Boss_Melee_Jump", 14f, false),
            new ClipSpec("Boss_Melee_NoShield_Jump", 15f, false),
            new ClipSpec("Boss_Ranged_Jump", 14f, false),
            new ClipSpec("Boss_Ranged_NoShield_Jump", 15f, false),
            new ClipSpec("Boss_Melee_Fall", 14f, false),
            new ClipSpec("Boss_Melee_NoShield_Fall", 15f, false),
            new ClipSpec("Boss_Ranged_Fall", 14f, false),
            new ClipSpec("Boss_Ranged_NoShield_Fall", 15f, false),

            // Stage 3: Melee Patterns (7)
            new ClipSpec("Boss_ShieldChargeAndSlam", 14f, false),
            new ClipSpec("Boss_ShieldPush", 14f, false),
            new ClipSpec("Boss_BatonSwing", 14f, false),
            new ClipSpec("Boss_ShoulderTackleCharge", 15f, false),
            new ClipSpec("Boss_ShoulderTacklePush", 15f, false),
            new ClipSpec("Boss_DoubleHorizontalSlash", 16f, false),
            new ClipSpec("Boss_GroundSlamShockwave", 12f, false),

            // Stage 4: Ranged Patterns (4)
            new ClipSpec("Boss_BackjumpSpreadShot", 14f, false),
            new ClipSpec("Boss_ThreeBurstLaserShot", 11f, false),
            new ClipSpec("Boss_FailedBackjumpStumble", 12f, false),
            new ClipSpec("Boss_OverheatSixBurstAndCool", 8f, false),

            // Stage 5: Status, Berserk, Down, Dead (10)
            new ClipSpec("Boss_ShieldBreakGroggy", 8f, false),
            new ClipSpec("Boss_Down", 5f, true),
            new ClipSpec("Boss_Ranged_Down", 5f, true),
            new ClipSpec("Boss_Dead", 10f, false),
            new ClipSpec("Boss_Ranged_Dead", 10f, false),
            new ClipSpec("Boss_Berserk_MeleeRush", 16f, true),
            new ClipSpec("Boss_Berserk_MeleeSwing", 18f, false),
            new ClipSpec("Boss_Berserk_MeleeThrow", 10f, false),
            new ClipSpec("Boss_Berserk_RangedBarrage", 16f, true),
            new ClipSpec("Boss_Berserk_RangedArmBlowout", 11f, false)
        };

        [MenuItem("Crow/Sprites/Boss/6. Wire Boss Animator, Projectiles, Bullets & Prefabs")]
        public static void WireStage6All()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("[BossStage6] Stop PlayMode before running Stage 6 wiring.");
                return;
            }

            if (!Directory.Exists(AnimDir))
            {
                Directory.CreateDirectory(AnimDir);
            }

            // 1. Build 41 Dual-Layer Boss AnimationClips (Body + VisorEye)
            var builtClips = new Dictionary<string, AnimationClip>(AllBossClips.Length);
            Sprite defaultBodySprite = null;
            Sprite defaultEyeSprite = null;

            foreach (ClipSpec spec in AllBossClips)
            {
                string bodySheetPath = $"{BossSheetsDir}/{spec.Name}.png";
                string eyeSheetPath = $"{BossSheetsDir}/{spec.Name}_Eye.png";
                Sprite[] bodySprites = LoadSortedSprites(bodySheetPath);
                Sprite[] eyeSprites = LoadSortedSprites(eyeSheetPath);

                if (bodySprites.Length == 0 || eyeSprites.Length == 0)
                {
                    Debug.LogError($"[BossStage6] Missing sliced sprites for {spec.Name} (body={bodySprites.Length}, eye={eyeSprites.Length})");
                    return;
                }

                if (spec.Name == "Boss_Melee_Idle")
                {
                    defaultBodySprite = bodySprites[0];
                    defaultEyeSprite = eyeSprites[0];
                }

                string clipPath = $"{AnimDir}/{spec.Name}.anim";
                builtClips[spec.Name] = CreateOrUpdateDualLayerClip(clipPath, spec.Fps, spec.Loop, bodySprites, eyeSprites);
            }

            // 2. Build Boss_Animator.controller containing all 41 states
            AnimatorController controller = BuildBossAnimatorController(ControllerPath, builtClips);

            // 3. Load projectile & bullet sprites
            Sprite[] shockwaveSprites = LoadSortedSprites($"{BossSheetsDir}/Boss_Projectile_Shockwave.png");
            Sprite[] thrownBatonSprites = LoadSortedSprites($"{BossSheetsDir}/Boss_Projectile_ThrownBaton.png");

            Sprite[] pistolEnemy = LoadSortedSprites($"{ProjSheetsDir}/Bullet_Pistol.png");
            Sprite[] pistolDeflected = LoadSortedSprites($"{ProjSheetsDir}/Bullet_Pistol_Deflected.png");
            Sprite[] smgEnemy = LoadSortedSprites($"{ProjSheetsDir}/Bullet_SMG.png");
            Sprite[] smgDeflected = LoadSortedSprites($"{ProjSheetsDir}/Bullet_SMG_Deflected.png");
            Sprite[] laserEnemy = LoadSortedSprites($"{ProjSheetsDir}/Bullet_LaserBolt.png");
            Sprite[] laserDeflected = LoadSortedSprites($"{ProjSheetsDir}/Bullet_LaserBolt_Deflected.png");
            Sprite[] berserkEnemy = LoadSortedSprites($"{ProjSheetsDir}/Bullet_BerserkOverdrive.png");
            Sprite[] berserkDeflected = LoadSortedSprites($"{ProjSheetsDir}/Bullet_BerserkOverdrive_Deflected.png");

            // 4. Wire EnemyProjectile.prefab (All 4 Enemy + 4 Deflected Bullet Types)
            WireEnemyProjectilePrefab(
                pistolEnemy, pistolDeflected,
                smgEnemy, smgDeflected,
                laserEnemy, laserDeflected,
                berserkEnemy, berserkDeflected);

            // 5. Wire Boss_Shockwave.prefab
            WireBossShockwavePrefab(shockwaveSprites);

            // 6. Wire Boss_SecurityRobot.prefab
            WireBossSecurityRobotPrefab(defaultBodySprite, defaultEyeSprite, controller, thrownBatonSprites);

            // 7. Sync active scene Boss_SecurityRobot instance if present and save scene cleanly
            SyncActiveSceneBossInstance(defaultBodySprite, defaultEyeSprite, controller, thrownBatonSprites);

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[BossStage6] Wired {builtClips.Count} dual-layer Boss AnimationClips, Boss_Animator.controller, Boss_SecurityRobot.prefab, Boss_Shockwave.prefab, and EnemyProjectile.prefab! SceneDirty={SceneManager.GetActiveScene().isDirty}");
        }

        private static Sprite[] LoadSortedSprites(string sheetPath)
        {
            Object[] all = AssetDatabase.LoadAllAssetsAtPath(sheetPath);
            var list = new List<Sprite>();
            foreach (Object obj in all)
            {
                if (obj is Sprite s) list.Add(s);
            }
            return list.OrderBy(s => ExtractTrailingIndex(s.name)).ToArray();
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

        private static AnimationClip CreateOrUpdateDualLayerClip(
            string clipPath,
            float fps,
            bool loop,
            Sprite[] bodySprites,
            Sprite[] eyeSprites)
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
            int count = Mathf.Min(bodySprites.Length, eyeSprites.Length);

            var bodyBinding = new EditorCurveBinding
            {
                type = typeof(SpriteRenderer),
                path = "",
                propertyName = "m_Sprite"
            };
            var eyeBinding = new EditorCurveBinding
            {
                type = typeof(SpriteRenderer),
                path = "VisorEye",
                propertyName = "m_Sprite"
            };

            var bodyKeys = new ObjectReferenceKeyframe[count];
            var eyeKeys = new ObjectReferenceKeyframe[count];
            for (int i = 0; i < count; i++)
            {
                float t = i / fps;
                bodyKeys[i] = new ObjectReferenceKeyframe { time = t, value = bodySprites[i] };
                eyeKeys[i] = new ObjectReferenceKeyframe { time = t, value = eyeSprites[i] };
            }

            AnimationUtility.SetObjectReferenceCurve(clip, bodyBinding, bodyKeys);
            AnimationUtility.SetObjectReferenceCurve(clip, eyeBinding, eyeKeys);

            AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            AnimationUtility.SetAnimationClipSettings(clip, settings);

            if (isNew) AssetDatabase.CreateAsset(clip, clipPath);
            else EditorUtility.SetDirty(clip);

            return clip;
        }

        private static AnimatorController BuildBossAnimatorController(string path, Dictionary<string, AnimationClip> clips)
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

            AnimatorStateMachine sm = controller.layers[0].stateMachine;
            foreach (var tr in sm.anyStateTransitions.ToArray()) sm.RemoveAnyStateTransition(tr);
            foreach (var et in sm.entryTransitions.ToArray()) sm.RemoveEntryTransition(et);
            foreach (var child in sm.states.ToArray()) sm.RemoveState(child.state);
            foreach (var childSm in sm.stateMachines.ToArray()) sm.RemoveStateMachine(childSm.stateMachine);

            int idx = 0;
            AnimatorState idleState = null;
            foreach (ClipSpec spec in AllBossClips)
            {
                int col = idx % 6;
                int row = idx / 6;
                Vector3 pos = new Vector3(260 + col * 240, 40 + row * 90, 0);
                AnimatorState st = sm.AddState(spec.Name, pos);
                st.motion = clips[spec.Name];
                if (spec.Name == "Boss_Melee_Idle")
                {
                    idleState = st;
                }
                idx++;
            }

            if (idleState != null)
            {
                sm.defaultState = idleState;
            }

            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();
            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            return AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
        }

        private static Material LoadLitSpriteMaterial()
        {
            string matPath = AssetDatabase.GUIDToAssetPath(SpriteLitMatGuid);
            return !string.IsNullOrEmpty(matPath) ? AssetDatabase.LoadAssetAtPath<Material>(matPath) : null;
        }

        private static void WireEnemyProjectilePrefab(
            Sprite[] pistolEnemy, Sprite[] pistolDeflected,
            Sprite[] smgEnemy, Sprite[] smgDeflected,
            Sprite[] laserEnemy, Sprite[] laserDeflected,
            Sprite[] berserkEnemy, Sprite[] berserkDeflected)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ProjectilePrefabPath);
            if (root == null)
            {
                Debug.LogError($"[BossStage6] Could not load {ProjectilePrefabPath}");
                return;
            }

            try
            {
                root.transform.localScale = Vector3.one;

                CircleCollider2D circleCol = root.GetComponent<CircleCollider2D>();
                if (circleCol != null)
                {
                    circleCol.radius = 0.20f;
                }

                MeshRenderer mr = root.GetComponent<MeshRenderer>();
                if (mr != null)
                {
                    mr.enabled = false;
                }

                Transform sprTr = root.transform.Find("BulletSprite");
                GameObject sprGo;
                if (sprTr == null)
                {
                    sprGo = new GameObject("BulletSprite");
                    sprTr = sprGo.transform;
                    sprTr.SetParent(root.transform, false);
                }
                else
                {
                    sprGo = sprTr.gameObject;
                    sprGo.SetActive(true);
                }

                sprGo.layer = root.layer;
                sprTr.localPosition = Vector3.zero;
                sprTr.localRotation = Quaternion.identity;
                sprTr.localScale = new Vector3(1.15f, 1.15f, 1f);

                SpriteRenderer sr = sprGo.GetComponent<SpriteRenderer>();
                if (sr == null) sr = sprGo.AddComponent<SpriteRenderer>();
                sr.sprite = pistolEnemy.Length > 0 ? pistolEnemy[0] : null;
                sr.color = Color.white;
                sr.sortingOrder = 28;
                Material litMat = LoadLitSpriteMaterial();
                if (litMat != null) sr.sharedMaterial = litMat;

                Projectile proj = root.GetComponent<Projectile>();
                if (proj != null)
                {
                    SerializedObject so = new SerializedObject(proj);
                    so.FindProperty("spriteRenderer").objectReferenceValue = sr;
                    SetSpriteArrayProp(so, "pistolEnemyFrames", pistolEnemy);
                    SetSpriteArrayProp(so, "pistolDeflectedFrames", pistolDeflected);
                    SetSpriteArrayProp(so, "smgEnemyFrames", smgEnemy);
                    SetSpriteArrayProp(so, "smgDeflectedFrames", smgDeflected);
                    SetSpriteArrayProp(so, "laserEnemyFrames", laserEnemy);
                    SetSpriteArrayProp(so, "laserDeflectedFrames", laserDeflected);
                    SetSpriteArrayProp(so, "berserkEnemyFrames", berserkEnemy);
                    SetSpriteArrayProp(so, "berserkDeflectedFrames", berserkDeflected);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, ProjectilePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void WireBossShockwavePrefab(Sprite[] shockwaveSprites)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(ShockwavePrefabPath);
            if (root == null)
            {
                Debug.LogError($"[BossStage6] Could not load {ShockwavePrefabPath}");
                return;
            }

            try
            {
                Transform sprTr = root.transform.Find("ShockwaveSprite");
                GameObject sprGo;
                if (sprTr == null)
                {
                    sprGo = new GameObject("ShockwaveSprite");
                    sprTr = sprGo.transform;
                    sprTr.SetParent(root.transform, false);
                }
                else
                {
                    sprGo = sprTr.gameObject;
                    sprGo.SetActive(true);
                }

                sprTr.localPosition = new Vector3(0f, 0f, -0.05f);
                sprTr.localRotation = Quaternion.identity;
                sprTr.localScale = new Vector3(2.30f, 2.30f, 1f);
                BoxCollider2D swCol = root.GetComponent<BoxCollider2D>();
                if (swCol != null)
                {
                    swCol.size = new Vector2(1.15f, 1.65f);
                    swCol.offset = new Vector2(0f, 0.825f);
                }

                SpriteRenderer sr = sprGo.GetComponent<SpriteRenderer>();
                if (sr == null) sr = sprGo.AddComponent<SpriteRenderer>();
                sr.sprite = shockwaveSprites.Length > 0 ? shockwaveSprites[0] : null;
                sr.color = Color.white;
                sr.sortingOrder = 25;
                Material litMat = LoadLitSpriteMaterial();
                if (litMat != null) sr.sharedMaterial = litMat;

                BossShockwave sw = root.GetComponent<BossShockwave>();
                if (sw != null)
                {
                    SerializedObject so = new SerializedObject(sw);
                    so.FindProperty("shockwaveRenderer").objectReferenceValue = sr;
                    SetSpriteArrayProp(so, "shockwaveFrames", shockwaveSprites);
                    so.ApplyModifiedPropertiesWithoutUndo();
                }

                PrefabUtility.SaveAsPrefabAsset(root, ShockwavePrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void WireBossSecurityRobotPrefab(
            Sprite defaultBodySprite,
            Sprite defaultEyeSprite,
            AnimatorController controller,
            Sprite[] thrownBatonSprites)
        {
            GameObject root = PrefabUtility.LoadPrefabContents(BossPrefabPath);
            if (root == null)
            {
                Debug.LogError($"[BossStage6] Could not load {BossPrefabPath}");
                return;
            }

            try
            {
                ConfigureBossHierarchy(root, defaultBodySprite, defaultEyeSprite, controller, thrownBatonSprites);
                PrefabUtility.SaveAsPrefabAsset(root, BossPrefabPath);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        private static void SyncActiveSceneBossInstance(
            Sprite defaultBodySprite,
            Sprite defaultEyeSprite,
            AnimatorController controller,
            Sprite[] thrownBatonSprites)
        {
            BossSecurityRobot sceneBoss = Object.FindFirstObjectByType<BossSecurityRobot>(FindObjectsInactive.Include);
            if (sceneBoss == null) return;

            Transform legacySceneVisor = sceneBoss.transform.Find("VisorEye");
            if (legacySceneVisor != null)
            {
                Object.DestroyImmediate(legacySceneVisor.gameObject);
            }

            ConfigureBossHierarchy(sceneBoss.gameObject, defaultBodySprite, defaultEyeSprite, controller, thrownBatonSprites);
            EditorUtility.SetDirty(sceneBoss);
            Scene activeScene = SceneManager.GetActiveScene();
            if (activeScene.isDirty)
            {
                EditorSceneManager.SaveScene(activeScene);
            }
        }

        private static void ConfigureBossHierarchy(
            GameObject root,
            Sprite defaultBodySprite,
            Sprite defaultEyeSprite,
            AnimatorController controller,
            Sprite[] thrownBatonSprites)
        {
            Material litMat = LoadLitSpriteMaterial();

            // 1. Disable legacy root SpriteRenderer
            SpriteRenderer rootSr = root.GetComponent<SpriteRenderer>();
            if (rootSr != null)
            {
                rootSr.enabled = false;
            }

            // 2. Disable legacy placeholder SpriteRenderers on FrontShield, BatonVisual, SMGVisual
            string[] hiddenVisualChildren = { "FrontShield", "BatonVisual", "SMGVisual" };
            foreach (string childName in hiddenVisualChildren)
            {
                Transform cTr = root.transform.Find(childName);
                if (cTr != null)
                {
                    SpriteRenderer cSr = cTr.GetComponent<SpriteRenderer>();
                    if (cSr != null)
                    {
                        cSr.enabled = false;
                        if (childName == "BatonVisual" && thrownBatonSprites.Length > 0)
                        {
                            cSr.sprite = thrownBatonSprites[0];
                            cSr.color = Color.white;
                        }
                    }
                }
            }

            // 3. Create or update BodyVisual child (holds Body SpriteRenderer + Animator)
            Transform bodyVisTr = root.transform.Find("BodyVisual");
            GameObject bodyVisGo;
            if (bodyVisTr == null)
            {
                bodyVisGo = new GameObject("BodyVisual");
                bodyVisTr = bodyVisGo.transform;
                bodyVisTr.SetParent(root.transform, false);
            }
            else
            {
                bodyVisGo = bodyVisTr.gameObject;
                bodyVisGo.SetActive(true);
            }

            bodyVisGo.layer = root.layer;
            bodyVisTr.localPosition = Vector3.zero;
            bodyVisTr.localRotation = Quaternion.identity;
            bodyVisTr.localScale = new Vector3(-3.10f, 3.10f, 1f); // default facingDirection = -1 (Left)

            SpriteRenderer bodySr = bodyVisGo.GetComponent<SpriteRenderer>();
            if (bodySr == null) bodySr = bodyVisGo.AddComponent<SpriteRenderer>();
            bodySr.enabled = true;
            bodySr.sprite = defaultBodySprite;
            bodySr.color = Color.white;
            bodySr.sortingOrder = 15;
            if (litMat != null) bodySr.sharedMaterial = litMat;

            Animator anim = bodyVisGo.GetComponent<Animator>();
            if (anim == null) anim = bodyVisGo.AddComponent<Animator>();
            anim.runtimeAnimatorController = controller;
            anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            anim.applyRootMotion = false;

            // 4. Create or update VisorEye child under BodyVisual (pixel-aligned dual layer!)
            Transform eyeTr = bodyVisTr.Find("VisorEye");
            GameObject eyeGo;
            if (eyeTr == null)
            {
                eyeGo = new GameObject("VisorEye");
                eyeTr = eyeGo.transform;
                eyeTr.SetParent(bodyVisTr, false);
            }
            else
            {
                eyeGo = eyeTr.gameObject;
                eyeGo.SetActive(true);
            }

            eyeGo.layer = root.layer;
            eyeTr.localPosition = new Vector3(0f, 0f, -0.01f);
            eyeTr.localRotation = Quaternion.identity;
            eyeTr.localScale = Vector3.one;

            SpriteRenderer eyeSr = eyeGo.GetComponent<SpriteRenderer>();
            if (eyeSr == null) eyeSr = eyeGo.AddComponent<SpriteRenderer>();
            eyeSr.enabled = true;
            eyeSr.sprite = defaultEyeSprite;
            eyeSr.color = new Color(0f, 0.90f, 1f, 1f); // Phase 1 Cyan Eye
            eyeSr.sortingOrder = 16;
            if (litMat != null) eyeSr.sharedMaterial = litMat;

            // 5. Wire BossSecurityRobot serialized references
            CapsuleCollider2D rootCap = root.GetComponent<CapsuleCollider2D>();
            if (rootCap != null)
            {
                rootCap.size = new Vector2(2.30f, 4.10f);
                rootCap.offset = new Vector2(0f, 2.05f);
            }
            BoxCollider2D rootBox = root.GetComponent<BoxCollider2D>();
            if (rootBox != null)
            {
                rootBox.size = new Vector2(2.30f, 4.10f);
                rootBox.offset = new Vector2(0f, 2.05f);
            }

            Transform hurtboxTr = root.transform.Find("BossHurtbox");
            if (hurtboxTr != null)
            {
                hurtboxTr.localPosition = new Vector3(0f, 2.05f, 0f);
                BoxCollider2D hbCol = hurtboxTr.GetComponent<BoxCollider2D>();
                if (hbCol != null)
                {
                    hbCol.size = new Vector2(2.40f, 4.10f);
                    hbCol.offset = Vector2.zero;
                }
            }

            Transform shieldTr = root.transform.Find("FrontShield");
            if (shieldTr != null)
            {
                shieldTr.localPosition = new Vector3(-1.38f, 1.95f, -0.05f);
                shieldTr.localScale = new Vector3(0.50f, 3.60f, 1f);
            }

            Transform meleeTr = root.transform.Find("MeleeHitbox");
            if (meleeTr != null)
            {
                meleeTr.localPosition = new Vector3(-1.90f, 1.75f, 0f);
                BoxCollider2D meleeCol = meleeTr.GetComponent<BoxCollider2D>();
                if (meleeCol != null)
                {
                    meleeCol.size = new Vector2(2.40f, 3.20f);
                    meleeCol.offset = Vector2.zero;
                }
            }

            Transform firePointTr = root.transform.Find("FirePoint");
            if (firePointTr != null)
                firePointTr.localPosition = new Vector3(-1.95f, 2.42f, 0f);

            Transform batonTr = root.transform.Find("BatonVisual");
            if (batonTr != null)
                batonTr.localPosition = new Vector3(-1.25f, 2.10f, -0.06f);

            Transform smgTr = root.transform.Find("SMGVisual");
            if (smgTr != null)
                smgTr.localPosition = new Vector3(-1.35f, 2.15f, -0.06f);

            BossSecurityRobot bossComp = root.GetComponent<BossSecurityRobot>();
            if (bossComp != null)
            {
                SerializedObject so = new SerializedObject(bossComp);
                so.FindProperty("bodyRenderer").objectReferenceValue = bodySr;
                so.FindProperty("visorEyeRenderer").objectReferenceValue = eyeSr;
                so.FindProperty("bossAnimator").objectReferenceValue = anim;
                so.FindProperty("visualBaseScale").floatValue = 3.10f;
                so.FindProperty("bossProjectileScale").floatValue = 2.0f;
                SetSpriteArrayProp(so, "thrownBatonFrames", thrownBatonSprites);
                so.ApplyModifiedPropertiesWithoutUndo();
            }
        }

        private static void SetSpriteArrayProp(SerializedObject so, string propName, Sprite[] sprites)
        {
            SerializedProperty prop = so.FindProperty(propName);
            if (prop == null) return;
            prop.arraySize = sprites != null ? sprites.Length : 0;
            for (int i = 0; i < prop.arraySize; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
            }
        }
    }
}
#endif
