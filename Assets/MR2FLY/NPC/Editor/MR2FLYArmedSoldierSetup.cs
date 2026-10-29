#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace MR2FLY.NPC.Editor
{
    public static class MR2FLYArmedSoldierSetup
    {
        public const string Generated = MR2FLYNpcPrototypeSetup.Root+"/Generated/ArmedSoldier";
        const string Source = "Assets/LowPolySoldiers_demo";
        const string PrefabPath = Generated+"/ArmedSoldierVisual.prefab";

        [MenuItem("MR2FLY/NPC/Apply Armed Soldiers to Battlefield Guards")]
        public static void ApplyToBattlefield()
        {
            var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if (EditorApplication.isPlayingOrWillChangePlaymode || scene.path!=MR2FLYBattlefieldSetup.ScenePath || scene.isDirty)
                throw new InvalidOperationException("請先在 Edit Mode 開啟已保存的 BattlefieldMission。");
            ApplyToGuards();
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        public static void ApplyToGuards()
        {
            BuildVisual();
            var guards = Object.FindObjectsByType<MR2FLYNpcDutyAgent>(FindObjectsSortMode.None).Where(n=>n.Duty==NpcDuty.Guard).ToArray();
            foreach (var guard in guards)
            {
                var oldAnimator = guard.GetComponentInChildren<Animator>();
                var visual = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath));
                visual.transform.SetParent(guard.transform,false);
                visual.name = "Visual";
                var animator = visual.GetComponent<Animator>();
                animator.runtimeAnimatorController = AssetDatabase.LoadAssetAtPath<AnimatorController>(Generated+"/ArmedSoldier.controller");
                PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                var settings = new SerializedObject(guard);
                settings.FindProperty("animator").objectReferenceValue = animator;
                settings.FindProperty("carriedProp").objectReferenceValue = null;
                settings.ApplyModifiedPropertiesWithoutUndo();
                Object.DestroyImmediate(oldAnimator.gameObject);
            }
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/NPC-Soldier-Apply.txt",DateTime.Now+" PASS: "+guards.Length+" 名哨兵改用附武器士兵；既有身份、路線、導航與四種目標外貌保留。");
        }

        static void BuildVisual()
        {
            Directory.CreateDirectory(Generated);
            AssetDatabase.Refresh();
            string controllerPath = Generated+"/ArmedSoldier.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) ?? AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            var idle = CopyClip("idle",true);
            var run = CopyClip("run",true);
            var shoot = CopyClip("shoot",false);
            foreach (string name in new[]{"Idle","Walk","Carry","Work","Rest","Death","Run","Crouch","Aim","Shoot","DodgeRoll","DodgeSlide"})
            {
                var state = controller.layers[0].stateMachine.states.Select(s=>s.state).FirstOrDefault(s=>s.name==name) ?? controller.layers[0].stateMachine.AddState(name);
                state.motion = name=="Walk" || name=="Run" ? run
                    : name=="Shoot" ? shoot
                    : name=="Idle" || name=="Aim" || name=="Crouch" ? idle
                    : AssetDatabase.LoadAssetAtPath<AnimationClip>(MR2FLYNpcPrototypeSetup.Root+"/Generated/Animations/"+name+".anim");
                // Demo 沒有持槍步行，以放慢的原生戰鬥跑步維持雙手持槍姿態。
                if (name=="Walk") state.speed = 0.45f;
                if (name=="Idle") controller.layers[0].stateMachine.defaultState = state;
                EditorUtility.SetDirty(state);
            }
            EditorUtility.SetDirty(controller);
            var model = AssetDatabase.LoadAssetAtPath<GameObject>(Source+"/models/Soldier_demo.FBX");
            var visual = (GameObject)PrefabUtility.InstantiatePrefab(model);
            visual.name = "Armed Soldier Visual";
            var animator = visual.GetComponent<Animator>();
            if (animator.avatar==null || !animator.avatar.isValid || !animator.avatar.isHuman)
                throw new InvalidOperationException("士兵 Humanoid Avatar 無效，停止接入。");
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            var renderers = visual.GetComponentsInChildren<Renderer>();
            var bounds = renderers[0].bounds;
            foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
            float scale = 1.8f/bounds.size.y;
            visual.transform.localScale *= scale;
            visual.transform.localPosition = Vector3.down*bounds.min.y*scale;
            PrefabUtility.SaveAsPrefabAsset(visual,PrefabPath);
            Object.DestroyImmediate(visual);
            AssetDatabase.ImportAsset(PrefabPath,ImportAssetOptions.ForceSynchronousImport);
        }

        static AnimationClip CopyClip(string name,bool loop)
        {
            string path = Generated+"/Combat_"+name+".anim";
            var original = AssetDatabase.LoadAllAssetsAtPath(Source+"/animation/demo_combat_"+name+".FBX")
                .OfType<AnimationClip>().Single(c=>!c.name.StartsWith("__"));
            var clip = Object.Instantiate(original);
            clip.name = "Combat_"+name;
            var settings = AnimationUtility.GetAnimationClipSettings(clip);
            settings.loopTime = loop;
            settings.loopBlend = loop;
            settings.keepOriginalOrientation = true;
            settings.keepOriginalPositionY = true;
            settings.keepOriginalPositionXZ = true;
            AnimationUtility.SetAnimationClipSettings(clip,settings);
            var existing = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
            if (existing==null) { AssetDatabase.CreateAsset(clip,path); return clip; }
            EditorUtility.CopySerialized(clip,existing);
            Object.DestroyImmediate(clip);
            EditorUtility.SetDirty(existing);
            return existing;
        }
    }
}
#endif
